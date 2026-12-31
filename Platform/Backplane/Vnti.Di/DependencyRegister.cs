using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using NHibernate;
using Vnti.Api.Common;
using Vnti.Api.Common.Federation;
using Vnti.Api.Common.Messaging;
using Vnti.Contracts.Federation;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Audit;
using Vnti.Core.Services.Identity;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Operator;
using Vnti.Core.Services.Payments;
using Vnti.Core.Services.Providers;
using Vnti.Core.Services.Security;
using Vnti.Infra.EventHandlers;
using Vnti.Infra.Integration;
using Vnti.Infra.Integration.Business;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security;
using Vnti.Infra.Security.Tokens;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Cards;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Services.Workflow;
using Vnti.Infra.Settings;

namespace Vnti.Di;

/// <summary>Composition root shared by the home and node API hosts (AMAN Aman.Di convention).</summary>
public static class DependencyRegister
{
    public const string VaultStoreKey = MessageDispatcher.VaultStoreKey;
    public const string SignInRateLimit = "sign-in";

    /// <summary>
    /// Composes one deployment (home:CC or node:CC) for one of its two processes (ADR-044): Main serves people and
    /// runs the scheduled work; Integration is the only door to other countries and outside systems and runs the
    /// outbox relay, the member list sync and the local Kafka consumer.
    /// </summary>
    public static WebApplicationBuilder AddVntiDeployment(this WebApplicationBuilder builder, StoreKind primaryStore, VntiHost host)
    {
        builder.Host.Properties[typeof(VntiHost)] = host;
        var configuration = builder.Configuration;
        var environment = builder.Environment;
        var options = configuration.GetSection(DeploymentOptions.Section).Get<DeploymentOptions>()
            ?? throw new InvalidOperationException("Missing Deployment configuration.");
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Issuer, "Deployment:Issuer");
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Audience, "Deployment:Audience");
        var country = options.ParseCountry(primaryStore);
        var deploymentId = options.DeploymentId(primaryStore);
        var services = builder.Services;

        services.AddSingleton(options);
        services.AddSingleton(new VntiHostRole(host));
        services.AddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();
        services.AddProblemDetails();
        services.ConfigureHttpJsonOptions(json => json.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
        services.AddSingleton<ICountryContextAccessor, HttpCountryContextAccessor>();
        services.AddHealthChecks();
        services.AddVntiCache(configuration, deploymentId);

        // Tokens (ADR-020): one RS256 key ring per deployment.
        var retention = TimeSpan.FromMinutes(options.AccessTokenMinutes) + TokenIssuerOptions.ClockSkew;
        services.AddSingleton(sp => CreateKeyRing(configuration["Tokens:SigningKeyPemPath"], environment, retention, sp.GetRequiredService<TimeProvider>(), allowEphemeralInDevelopment: true));
        services.AddSingleton(new TokenIssuerOptions(options.Issuer, options.Audience, TimeSpan.FromMinutes(options.AccessTokenMinutes)));
        services.AddSingleton<SvcAccessToken>();
        services.AddSingleton(new PasswordHasher(configuration.GetValue("Security:PasswordIterations", PasswordHasher.DefaultIterations)));
        services.AddSingleton(_ => CreateFieldProtector(configuration, environment, primaryStore == StoreKind.Home ? "Vault" : "Node"));

        // ADR-058: encrypted documents in the country's object storage (RustFS) when ObjectStorage:Enabled; one bucket per deployment.
        var objectStorage = configuration.GetSection(Vnti.Infra.Storage.ObjectStorageOptions.Section).Get<Vnti.Infra.Storage.ObjectStorageOptions>() ?? new();
        if (objectStorage.Enabled)
        {
            objectStorage.Bucket ??= "vnti-" + deploymentId.Replace(':', '-').ToLowerInvariant();
            services.AddSingleton<Vnti.Infra.Storage.IObjectStore>(_ => new Vnti.Infra.Storage.S3ObjectStore(objectStorage));
            services.AddSingleton(sp => new Vnti.Infra.Storage.DocumentContent(sp.GetRequiredService<Vnti.Infra.Storage.IObjectStore>()));
        }
        else
        {
            services.AddSingleton(new Vnti.Infra.Storage.DocumentContent(null));
        }

        // Persistence: one session factory per store this host owns; one unit of work per request or message.
        var primaryConnection = configuration.GetConnectionString(primaryStore.ToString())
            ?? throw new InvalidOperationException($"Missing ConnectionStrings:{primaryStore}.");
        var openSearch = SearchRegistration.ReadOpenSearch(configuration);
        services.AddSingleton(_ => SessionFactoryBuilder.Build(primaryStore, primaryConnection, SearchRegistration.SyncsStore(openSearch, primaryStore, primaryStore)));
        services.AddScoped(sp => new UnitOfWork(sp.GetRequiredService<ISessionFactory>()));
        services.AddSingleton(sp => new SvcAudit(sp.GetRequiredService<ISessionFactory>(), primaryStore, country, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISvcAudit>(sp => sp.GetRequiredService<SvcAudit>());
        if (primaryStore == StoreKind.Home)
        {
            var vaultConnection = configuration.GetConnectionString(nameof(StoreKind.Vault))
                ?? throw new InvalidOperationException("Missing ConnectionStrings:Vault.");
            services.AddKeyedSingleton<ISessionFactory>(VaultStoreKey, (_, _) => SessionFactoryBuilder.Build(StoreKind.Vault, vaultConnection, SearchRegistration.SyncsStore(openSearch, primaryStore, StoreKind.Vault)));
            services.AddKeyedScoped(VaultStoreKey, (sp, _) => new UnitOfWork(sp.GetRequiredKeyedService<ISessionFactory>(VaultStoreKey)));
            services.AddKeyedSingleton(VaultStoreKey, (sp, _) => new SvcAudit(sp.GetRequiredKeyedService<ISessionFactory>(VaultStoreKey), StoreKind.Vault, null, sp.GetRequiredService<TimeProvider>()));
        }

        services.AddVntiSearch(configuration, primaryStore, country?.Value ?? "home");
        services.AddScoped<SvcAccountAuth>();

        AddFederation(builder, deploymentId, primaryStore);
        var adapters = new AdapterRegistry(configuration.GetSection("Integrations:Adapters").Get<List<AdapterDeclaration>>() ?? [], country?.Value ?? "home");
        services.AddSingleton(adapters);
        AddProviders(builder, primaryStore);

        // ADR-052: a home service also accepts its own country's staff tokens, issued by the node, for citizen profile work.
        var countryStaff = primaryStore == StoreKind.Home ? CountryStaffOptions(configuration) : null;
        var authentication = services.AddAuthentication(countryStaff is null ? JwtBearerDefaults.AuthenticationScheme : StaffOrOwnScheme).AddJwtBearer();
        if (countryStaff is not null)
        {
            services.AddHttpClient(CountryStaffTokens.Scheme, http => http.Timeout = TimeSpan.FromSeconds(5));
            services.AddSingleton(sp => new CountryStaffTokens(countryStaff, options.CountryCode ?? throw new InvalidOperationException("Deployment:CountryCode is required with Home:CountryStaff."), sp.GetRequiredService<IHttpClientFactory>().CreateClient(CountryStaffTokens.Scheme), sp.GetRequiredService<TimeProvider>()));
            authentication.AddJwtBearer(CountryStaffTokens.Scheme);
            authentication.AddPolicyScheme(StaffOrOwnScheme, StaffOrOwnScheme, policy => policy.ForwardDefaultSelector = context =>
            {
                var header = context.Request.Headers.Authorization.ToString();
                var token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : string.Empty;
                return token.Length > 0 && context.RequestServices.GetRequiredService<CountryStaffTokens>().IsCountryStaffToken(token)
                    ? CountryStaffTokens.Scheme
                    : JwtBearerDefaults.AuthenticationScheme;
            });
            services.AddOptions<JwtBearerOptions>(CountryStaffTokens.Scheme)
                .Configure<CountryStaffTokens>((jwt, staff) =>
                {
                    jwt.MapInboundClaims = false;
                    jwt.TokenValidationParameters = staff.CreateValidationParameters();
                    jwt.Events = new JwtBearerEvents
                    {
                        OnAuthenticationFailed = context => AccessDenial.AuditAsync(context.HttpContext, "authentication.rejected", "country staff token failed validation"),
                        OnTokenValidated = async context =>
                        {
                            var (principal, problem) = staff.Map(context.Principal!);
                            if (principal is null)
                            {
                                await AccessDenial.AuditAsync(context.HttpContext, "authentication.rejected", problem!);
                                context.Fail(problem!);
                                return;
                            }

                            context.Principal = principal;
                        },
                    };
                });
        }

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<SvcAccessToken>((jwt, tokens) =>
            {
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = tokens.CreateValidationParameters();
                jwt.Events = new JwtBearerEvents
                {
                    OnAuthenticationFailed = context => AccessDenial.AuditAsync(context.HttpContext, "authentication.rejected", "token failed validation"),
                };
            });

        // Sign-in throttling per client address, on top of account lockout (ADR-020).
        services.AddSingleton(new UnknownAddressLimit(configuration.GetValue("Security:UnknownAddressPerMinute", 5)));
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(SignInRateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = configuration.GetValue("Security:SignInPerMinute", 20), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });

        return builder;
    }

    private const string StaffOrOwnScheme = "StaffOrOwn";

    private static CountryStaffTokenOptions? CountryStaffOptions(IConfiguration configuration)
    {
        var section = configuration.GetSection(CountryStaffTokenOptions.Section);
        var issuer = section["Issuer"];
        if (string.IsNullOrWhiteSpace(issuer))
        {
            return null;
        }

        var audience = section["Audience"];
        var jwks = section["JwksUrl"];
        if (string.IsNullOrWhiteSpace(audience) || !Uri.TryCreate(jwks, UriKind.Absolute, out var jwksUrl))
        {
            throw new InvalidOperationException($"{CountryStaffTokenOptions.Section} needs Issuer, Audience and an absolute JwksUrl.");
        }

        return new CountryStaffTokenOptions(issuer, audience, jwksUrl);
    }

    /// <summary>National Node services (destination case management).</summary>
    public static WebApplicationBuilder AddVntiNode(this WebApplicationBuilder builder)
    {
        var configuration = builder.Configuration;
        var services = builder.Services;
        var options = configuration.GetSection(DeploymentOptions.Section).Get<DeploymentOptions>()!;
        var country = options.ParseCountry(StoreKind.Node)!.Value;
        var publicBaseUrl = new Uri(configuration["Node:PublicBaseUrl"] ?? options.Issuer);
        var returnUrl = new Uri(configuration["Node:PaymentReturnUrl"] ?? "http://localhost:3000/applications");
        var webhookSecret = configuration["Payments:WebhookSecret"];
        if (string.IsNullOrWhiteSpace(webhookSecret))
        {
            webhookSecret = RequireEphemeral(builder.Environment, "Payments:WebhookSecret");
        }

        services.AddSingleton(_ => LoadAnswerKey(configuration["Federation:AnswerKeyPemPath"]));

        var programme = configuration.GetSection("Node:Programme").Get<CountryProgramme>() ?? new CountryProgramme();
        if (programme.Validate() is { Count: > 0 } programmeProblems)
        {
            throw new InvalidOperationException(string.Join("; ", programmeProblems));
        }

        var returnUrls = (configuration.GetSection("Node:PaymentReturnUrls").Get<Dictionary<string, string>>() ?? [])
            .ToDictionary(p => p.Key.ToUpperInvariant(), p => new Uri(p.Value), StringComparer.Ordinal);
        services.AddSingleton(new NodeSettings(country, publicBaseUrl, returnUrl, webhookSecret) { IntegrationBaseUrl = configuration["Node:IntegrationBaseUrl"] is { Length: > 0 } integrationUrl ? new Uri(integrationUrl) : null!, Programme = programme, PaymentReturnUrls = returnUrls, LegalBasis = configuration.GetSection(LegalBasisRegister.Section).Get<LegalBasisRegister>() ?? new LegalBasisRegister() });
        services.AddScoped(sp => StaffAccounts(sp, sp.GetRequiredService<NodeSettings>().CountryValue));

        // ADR-073: Payments:Collection = operator sends this country's checkouts and reconciliation to the operator
        // payment service (Payments:OperatorBaseUrl), signed with the country's webhook secret; country (default) keeps its own merchant.
        var collection = configuration["Payments:Collection"] ?? FeeCollectionMode.Country;
        if (!FeeCollectionMode.IsKnown(collection))
        {
            throw new InvalidOperationException($"Payments:Collection must be '{FeeCollectionMode.Country}' or '{FeeCollectionMode.Operator}'.");
        }

        services.AddSingleton(new FeeCollectionMode(collection));
        if (collection == FeeCollectionMode.Operator)
        {
            var operatorUrl = configuration["Payments:OperatorBaseUrl"] is { Length: > 0 } configuredOperator
                ? new Uri(configuredOperator)
                : throw new InvalidOperationException("Payments:OperatorBaseUrl is required with Payments:Collection = operator.");
            services.AddHttpClient("operator-payments", http =>
            {
                http.BaseAddress = operatorUrl;
                http.Timeout = TimeSpan.FromSeconds(15);
            });
            services.AddTransient<IPaymentProvider>(sp => new Vnti.Infra.Integration.Operator.OperatorPaymentClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient("operator-payments"), country.Value, webhookSecret, sp.GetRequiredService<TimeProvider>()));
        }

        // ADR-039: roles, exceptions, integration clients and settings of this node.
        services.AddScoped(sp => new SvcRoles(sp.GetRequiredService<UnitOfWork>(), sp.GetRequiredService<SvcAudit>(), sp.GetRequiredService<TimeProvider>(), country.Value));
        services.AddScoped(sp => new SvcIntegrationClients(sp.GetRequiredService<UnitOfWork>(), sp.GetRequiredService<SvcAudit>(), sp.GetRequiredService<SvcAccessToken>(), sp.GetRequiredService<GrantTokenService>(), sp.GetRequiredService<FieldProtector>(), sp.GetRequiredService<IMemberDirectory>(), sp.GetRequiredService<TimeProvider>(), country.Value));
        // ADR-047: the credentials other countries gave this one; only the node asks for their tokens.
        services.AddScoped(sp => new SvcPartnerAccess(sp.GetRequiredService<UnitOfWork>(), sp.GetRequiredService<SvcAudit>(), sp.GetRequiredService<FieldProtector>(), sp.GetRequiredService<IMemberDirectory>(), sp.GetRequiredService<TimeProvider>(), country.Value));
        services.AddSingleton<IGrantTokenSource, NodeGrantTokenSource>();
        AddCountrySettings(services, country.Value);

        // ADR-038: workflow design and runs. HTTP steps call only connections named in configuration, without redirects.
        services.AddSingleton(configuration.GetSection(WorkflowConnectionOptions.Section).Get<WorkflowConnectionOptions>() ?? new WorkflowConnectionOptions());
        services.AddHttpClient(SvcWorkflowHttp.ClientName).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddSingleton<WorkflowConnectionsCache>();
        services.AddScoped(sp => new SvcWorkflowHttp(sp.GetRequiredService<IHttpClientFactory>().CreateClient(SvcWorkflowHttp.ClientName), sp.GetRequiredService<WorkflowConnectionOptions>(), sp.GetRequiredService<WorkflowConnectionsCache>(), sp.GetRequiredService<FieldProtector>()));
        services.AddScoped<SvcWorkflowConnections>();
        services.AddScoped<SvcWorkflowFacts>();
        services.AddScoped<SvcOwnHistory>();
        services.AddScoped<Vnti.Infra.Services.Identity.SvcStaffDirectory>();
        services.AddScoped<SvcWorkflowBlocks>();
        services.AddScoped<SvcActivityCatalogue>();
        services.AddScoped<Vnti.Infra.Services.Notifications.SvcStaffNotifications>();
        services.AddScoped<SvcRiskMatrices>();
        services.AddScoped<SvcCountryForms>();
        services.AddScoped<SvcCountryLookups>();
        services.AddScoped<SvcWorkflowRuns>();
        services.AddScoped<SvcWorkflowLibrary>();
        services.AddScoped<SvcWorkflowPackages>();
        var credentialRetention = TimeSpan.FromDays(400);
        services.AddSingleton(sp => new CredentialSigner(
            CreateKeyRing(configuration["Credentials:SigningKeyPemPath"], builder.Environment, credentialRetention, sp.GetRequiredService<TimeProvider>(), allowEphemeralInDevelopment: false),
            CreateIssuerCertificate(configuration, builder.Environment, publicBaseUrl.ToString().TrimEnd('/'), sp.GetRequiredService<TimeProvider>()),
            options.Issuer,
            publicBaseUrl.ToString().TrimEnd('/')));
        services.AddScoped<AssertionReplayGuard>();
        services.AddSingleton<AdapterSettingsCache>();
        services.AddScoped<SvcAdapterSettings>();
        services.AddHttpClient<StatusListFetcher>(client => client.Timeout = TimeSpan.FromSeconds(10));

        services.AddScoped<SvcProducts>();
        services.AddScoped<SvcNotificationTemplates>();
        services.AddScoped<SvcCarrierPolicy>();
        services.AddScoped<SvcCaseStatus>();
        services.AddScoped<SvcIntake>();
        services.AddSingleton<IPlatformFeeSource>(sp => new FilePlatformFeeSource(
            configuration["Payments:PlatformFeeSchedulePath"] ?? string.Empty, country.Value, sp.GetRequiredService<TrustRegistry>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<FilePlatformFeeSource>>()));
        services.AddScoped<SvcFeeCheckout>();
        services.AddScoped<SvcFeeLedger>();
        services.AddScoped<SvcSettlement>();
        services.AddScoped<SvcPayments>();
        services.AddScoped<SvcWorkflowRuntime>();
        services.AddScoped<SvcAuthorisations>();
        services.AddScoped<SvcBorderWriteBack>();
        services.AddScoped<SvcNationalAuthorisation>();
        services.AddScoped<Vnti.Infra.Services.Trips.SvcEntryRights>();
        services.AddScoped<SvcDestinationIdentity>();
        services.AddSingleton(configuration.GetSection(WalletIssuanceOptions.Section).Get<WalletIssuanceOptions>() ?? new WalletIssuanceOptions());
        services.AddScoped<SvcWalletIssuance>();
        services.AddScoped<CaseAccess>();
        services.AddScoped<SvcCaseReview>();
        services.AddScoped<SvcDecisionNotices>();
        services.AddScoped<SvcNodeReports>();
        services.AddScoped<SvcCrossBorder>();
        services.AddScoped<SvcCountryProfile>();
        services.AddScoped<SvcScreening>();
        services.AddScoped<SvcRiskAssessment>();
        services.AddScoped<SvcScheduledJobs>();
        services.AddScoped<SvcMovement>();
        services.AddScoped<SvcTripChecks>();
        services.AddScoped<Vnti.Infra.Services.Movement.SvcCaseTravel>();
        services.AddScoped<SvcTripClearances>();
        services.AddScoped<SvcTripPage>();
        services.AddScoped<Vnti.Infra.Services.Settings.SvcSettingsChoices>();
        services.AddSingleton(configuration.GetSection("Retention").Get<CaseRetentionOptions>() ?? new CaseRetentionOptions());
        services.AddScoped<SvcCaseRetention>();
        services.AddSingleton(sp => new NodeJobsWorker(
            sp.GetRequiredService<ISessionFactory>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            TimeSpan.FromSeconds(configuration.GetValue("Jobs:IntervalSeconds", 60)),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<NodeJobsWorker>>()));
        if (RunsScheduledWork(builder) && configuration.GetValue("Jobs:Enabled", true))
        {
            services.AddHostedService(sp => sp.GetRequiredService<NodeJobsWorker>());
        }
        services.AddScoped<SvcVerification>();
        services.AddScoped<SvcPresentations>();
        services.AddSingleton(new DisclosurePolicy(configuration.GetSection("Disclosure:Withhold").Get<Dictionary<string, string>>() ?? []));

        services.AddScoped<IMessageHandler, SubmissionPackageHandler>();
        services.AddScoped<IMessageHandler, ApplicantResponseHandler>();
        services.AddScoped<IMessageHandler, WithdrawHandler>();
        services.AddScoped<IMessageHandler, ReinstateHandler>();
        services.AddScoped<IMessageHandler, ReconsiderationRequestHandler>();
        services.AddScoped<IMessageHandler, DocumentChangedHandler>();
        services.AddScoped<IMessageHandler, RelinkRequestHandler>();
        services.AddScoped<IMessageHandler, WorkflowAdvanceHandler>();
        services.AddScoped<IMessageHandler, BorderWriteBackHandler>();
        services.AddScoped<IMessageHandler, NationalAuthorisationSyncHandler>();
        services.AddScoped<IMessageHandler, EntryRightRequestedHandler>();
        services.AddScoped<IMessageHandler, EntryRightApplyHandler>();
        services.AddScoped<IMessageHandler, CountryRequestHandler>();
        services.AddScoped<IMessageHandler, CountryRequestAcknowledgedHandler>();
        services.AddScoped<IMessageHandler, CountryRequestClarificationHandler>();
        services.AddScoped<IMessageHandler, CountryRequestClarifiedHandler>();
        services.AddScoped<IMessageHandler, CountryRequestWithdrawnHandler>();
        services.AddScoped<IMessageHandler, TrustStoreChangedHandler>();
        services.AddScoped<IMessageHandler, DataAccessAnswerHandler>();
        services.AddScoped<IMessageHandler, EmployerChangedHandler>();
        services.AddScoped<IMessageHandler, WalletResetHandler>();
        services.AddScoped<IMessageHandler, TripDeclaredHandler>();
        services.AddScoped<IMessageHandler, TripCancelledHandler>();
        services.AddScoped<IMessageHandler, IssuerConsultationResultHandler>();
        return builder;
    }

    /// <summary>Platform Home services. Vault-bound services receive the vault unit of work and audit chain explicitly.</summary>
    public static WebApplicationBuilder AddVntiHome(this WebApplicationBuilder builder)
    {
        var services = builder.Services;
        var configuration = builder.Configuration;
        var homeCountry = (configuration["Deployment:CountryCode"] ?? string.Empty).ToUpperInvariant();
        var nationalityCode = (configuration["Home:NationalityCode"] ?? string.Empty).ToUpperInvariant();
        if (nationalityCode.Length != 3)
        {
            throw new InvalidOperationException("Home:NationalityCode must be the 3-letter nationality code (ICAO Doc 9303) of this country's nationals.");
        }

        services.AddSingleton(new HomeSettings(new Uri(configuration["Home:TravellerPortalUrl"] ?? "http://localhost:3000"), homeCountry, nationalityCode, configuration.GetValue("Home:SealedAnswers", false)));

        static T Vault<T>(IServiceProvider sp, params object[] extra) => ActivatorUtilities.CreateInstance<T>(
            sp,
            [sp.GetRequiredKeyedService<UnitOfWork>(VaultStoreKey), sp.GetRequiredKeyedService<SvcAudit>(VaultStoreKey), .. extra]);

        services.AddKeyedScoped(VaultStoreKey, (sp, _) => Vault<SvcAccountAuth>(sp));
        services.AddScoped(sp => Vault<SvcTravellerAccounts>(sp, sp.GetRequiredKeyedService<SvcAccountAuth>(VaultStoreKey)));
        services.AddSingleton(new DocumentTypeCatalogue(configuration.GetSection("Profile:DocumentTypes").Get<List<DocumentTypeDefinition>>()));
        services.AddSingleton(new KycProviderRegistry(configuration.GetSection("Providers:Kyc").Get<List<Vnti.Core.Services.Providers.ProviderRegistration>>() ?? []));
        services.AddScoped(sp => Vault<SvcIdentityContinuity>(sp));
        services.AddSingleton<Vnti.Infra.Security.Chip.ChipAuthenticityTerminal>();
        // ADR-075: the real identity check of the traveller app.
        services.AddSingleton((configuration.GetSection(IdentityCaptureOptions.Section).Get<IdentityCaptureOptions>() ?? new IdentityCaptureOptions())
            .Validated(development: builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing")));
        services.AddSingleton<Vnti.Infra.Security.IdentityCaptureTerminal>();
        services.AddScoped(sp => Vault<SvcFacePhotos>(sp));
        services.AddScoped(sp => Vault<SvcProfile>(sp));
        services.AddScoped(sp => Vault<SvcDuplicateReview>(sp));
        services.AddScoped(sp => Vault<SvcDocumentReview>(sp));
        services.AddSingleton<CatalogueCache>();
        services.AddScoped<SvcCatalogue>();
        // ADR-073: the operator's shared traveller home page content, pulled and checked against the pinned key.
        services.AddSingleton(configuration.GetSection(HomeSharedContentOptions.Section).Get<HomeSharedContentOptions>() ?? new HomeSharedContentOptions());
        services.AddSingleton(_ => new OperatorContentSource(
            configuration["Operator:BaseUrl"] is { Length: > 0 } operatorUrl ? new Uri(operatorUrl.TrimEnd('/') + "/") : null,
            configuration["Operator:ContentKeyPath"] is { Length: > 0 } contentKeyPath ? LoadPublicKey(contentKeyPath) : null));
        services.AddScoped<SvcSharedContentCopy>();
        services.AddHttpClient(Vnti.Api.Common.Operator.SharedContentSync.Client, http => http.Timeout = TimeSpan.FromSeconds(15));
        services.AddSingleton<Vnti.Api.Common.Operator.SharedContentSync>();
        if (RunsScheduledWork(builder))
        {
            services.AddHostedService(sp => sp.GetRequiredService<Vnti.Api.Common.Operator.SharedContentSync>());
        }

        services.AddScoped<SvcTrustStore>();
        // ADR-057: PKD pulls go only to configured hosts, never follow redirects and carry no cookies.
        services.AddSingleton(configuration.GetSection(PkdOptions.Section).Get<PkdOptions>() ?? new PkdOptions());
        services.AddHttpClient(SvcPkdSync.ClientName, http => http.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddScoped(sp => ActivatorUtilities.CreateInstance<SvcPkdSync>(sp, sp.GetRequiredService<IHttpClientFactory>().CreateClient(SvcPkdSync.ClientName)));
        services.AddScoped(sp => StaffAccounts(sp, null));
        services.AddScoped(sp => new SvcRoles(sp.GetRequiredService<UnitOfWork>(), sp.GetRequiredService<SvcAudit>(), sp.GetRequiredService<TimeProvider>(), null));
        AddCountrySettings(services, homeCountry);
        services.AddSingleton(configuration.GetSection(HomeProgrammeOptions.Section).Get<HomeProgrammeOptions>() ?? new HomeProgrammeOptions());
        services.AddScoped(sp => Vault<SvcSubmissions>(sp));
        services.AddScoped(sp => Vault<SvcDataRights>(sp));
        var homeWallet = configuration.GetSection("Wallet").Get<HomeWalletOptions>() ?? new HomeWalletOptions();
        services.AddSingleton(new HomeWalletOptions { CredentialIssuers = new Dictionary<string, string>(homeWallet.CredentialIssuers, StringComparer.OrdinalIgnoreCase) });
        services.AddScoped(sp => Vault<SvcWalletSignIn>(sp));

        // ADR-027 decision 7: the home service as wallet provider for the VNTI Android app.
        var walletProvider = configuration.GetSection(WalletProviderOptions.Section).Get<WalletProviderOptions>() ?? new WalletProviderOptions();
        services.AddSingleton(walletProvider);
        services.AddSingleton(sp => new WalletProviderCertificate(
            !string.IsNullOrWhiteSpace(walletProvider.SigningKeyPemPath) && !string.IsNullOrWhiteSpace(walletProvider.CertificateChainPemPath)
                ? IssuerCertificate.Load(walletProvider.SigningKeyPemPath, walletProvider.CertificateChainPemPath)
                : builder.Environment.IsEnvironment("Testing")
                    ? IssuerCertificate.CreateEphemeral(walletProvider.Issuer, sp.GetRequiredService<TimeProvider>())
                    : throw new InvalidOperationException("WalletProvider:SigningKeyPemPath and WalletProvider:CertificateChainPemPath are required; run the dev secrets tool or issue the certificate from the operator wallet provider CA.")));
        services.AddHttpClient(nameof(HttpAndroidRevocationList), client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddSingleton<IAndroidRevocationList>(sp => sp.GetRequiredService<HttpAndroidRevocationList>());
        services.AddSingleton(sp => new HttpAndroidRevocationList(sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(HttpAndroidRevocationList)), walletProvider, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<SvcWalletProvider>();
        services.AddScoped(sp => Vault<SvcDisclosureLog>(sp));
        services.AddScoped(sp => Vault<SvcFinancialEvidence>(sp));
        // O14: the malware scanner for uploads; "none" until a country chooses an engine (its Business project may replace it).
        var scanOptions = configuration.GetSection(AttachmentScanOptions.Section).Get<AttachmentScanOptions>() ?? new AttachmentScanOptions();
        services.AddSingleton(scanOptions);
        services.AddSingleton<IDocumentScanner>(scanOptions.Scanner switch
        {
            "simulator" => new SimulatedDocumentScanner(),
            "none" => new NoDocumentScanner(),
            var other => throw new InvalidOperationException($"Attachments:Scanner '{other}' is not known (none, simulator)."),
        });
        services.AddScoped(sp => Vault<SvcAttachments>(sp));
        services.AddSingleton(configuration.GetSection(CardOptions.Section).Get<CardOptions>() ?? new CardOptions());
        services.AddSingleton(sp => new PhoneWalletPasses(configuration.GetSection(PhoneWalletOptions.Section).Get<PhoneWalletOptions>() ?? new PhoneWalletOptions(), sp.GetRequiredService<TimeProvider>()));
        services.AddScoped(sp => Vault<SvcCards>(sp));
        services.AddScoped(sp => Vault<SvcTravellerEntryRights>(sp));
        services.AddScoped(sp => Vault<SvcTrips>(sp));
        services.AddScoped(sp => Vault<SvcOurTravellersTrips>(sp));

        services.AddSingleton(sp => new HomeJobsWorker(
            sp.GetRequiredKeyedService<ISessionFactory>(VaultStoreKey),
            sp.GetRequiredService<IServiceScopeFactory>(),
            TimeSpan.FromSeconds(configuration.GetValue("Jobs:IntervalSeconds", 300)),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<HomeJobsWorker>>()));
        if (RunsScheduledWork(builder) && configuration.GetValue("Jobs:Enabled", true))
        {
            services.AddHostedService(sp => sp.GetRequiredService<HomeJobsWorker>());
        }

        services.AddScoped<IMessageHandler, StatusChangedHandler>();
        services.AddScoped<IMessageHandler, DisclosureNoticeHandler>();
        services.AddScoped<IMessageHandler, FirstEntryRecordedHandler>();
        services.AddScoped<IMessageHandler, CardIssuanceRequestedHandler>();
        services.AddScoped<IMessageHandler, TripCheckResultHandler>();
        services.AddScoped<IMessageHandler, EntryRightStatusHandler>();
        services.AddScoped<IMessageHandler, IssuerConsultationRequestHandler>();
        services.AddScoped<IMessageHandler, ProductPublishedHandler>();
        services.AddScoped<IMessageHandler, CarrierPolicyPublishedHandler>();
        services.AddScoped<IMessageHandler, CountryProfileHandler>();
        services.AddScoped<IMessageHandler, CountryGrantChangedHandler>();
        services.AddSingleton<IGrantTokenSource, HomeGrantTokenSource>();
        services.AddScoped<IMessageHandler>(sp => ActivatorUtilities.CreateInstance<NotifyTravellerHandler>(sp, sp.GetRequiredKeyedService<UnitOfWork>(VaultStoreKey)));
        return builder;
    }

    private static void AddFederation(WebApplicationBuilder builder, string deploymentId, StoreKind primaryStore)
    {
        var configuration = builder.Configuration;
        var services = builder.Services;
        var federation = configuration.GetSection(FederationOptions.Section).Get<FederationOptions>() ?? new FederationOptions();
        services.AddSingleton(federation);
        services.AddSingleton(sp => new TrustRegistry(sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ICertificateRoots, TrustRegistryCertificateRoots>();
        services.AddHostedService(sp => new TrustBundleLoader(sp.GetRequiredService<TrustRegistry>(), federation.TrustBundlePath, federation.PinnedRootsPath, TimeSpan.FromSeconds(federation.TrustBundleReloadSeconds), builder.Environment, sp.GetRequiredService<ILogger<TrustBundleLoader>>()));
        services.AddSingleton(sp =>
        {
            var ring = CreateKeyRing(federation.SigningKeyPemPath, builder.Environment, TimeSpan.FromDays(1), sp.GetRequiredService<TimeProvider>(), allowEphemeralInDevelopment: false);
            return new FederationSigningKey(new SigningCredentials(ring.ActiveKey, SecurityAlgorithms.RsaSha256));
        });
        services.AddSingleton(sp => new EnvelopeSigner(deploymentId, sp.GetRequiredService<FederationSigningKey>().Credentials, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new AttestationService(deploymentId, sp.GetRequiredService<FederationSigningKey>().Credentials, sp.GetRequiredService<TrustRegistry>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ISourceAttestations, SourceAttestations>();

        // ADR-047: what this country grants the other members, checked on every message from them.
        services.AddSingleton(new OwnCountry(Deployments.CountryOf(deploymentId) ?? string.Empty));
        services.AddSingleton(sp => new GrantTokenService(deploymentId, sp.GetRequiredService<FederationSigningKey>().Credentials, sp.GetRequiredService<TrustRegistry>(), sp.GetRequiredService<TimeProvider>()));
        services.AddScoped(sp => new SvcCountryGrants(sp.GetRequiredService<UnitOfWork>(), sp.GetRequiredService<SvcAudit>(), primaryStore));
        services.AddScoped<CountryGrantCheck>();
        services.AddSingleton<IMemberDirectory, TrustRegistryMemberDirectory>();
        services.AddSingleton(sp => new MemberListPublisher(deploymentId, sp.GetRequiredService<FederationSigningKey>().Credentials, sp.GetRequiredService<TrustRegistry>(), sp.GetRequiredService<TimeProvider>()));
        services.AddHttpClient(MemberListSync.ClientName, client => client.Timeout = TimeSpan.FromSeconds(15));
        if (federation.MemberListSyncSeconds > 0 && HostOf(builder) == VntiHost.Integration)
        {
            services.AddHostedService(sp => new MemberListSync(
                sp.GetRequiredService<TrustRegistry>(), sp.GetRequiredService<IHttpClientFactory>(), federation, deploymentId,
                sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<MemberListSync>>()));
        }
        services.AddSingleton(sp => new EnvelopeVerifier(deploymentId, sp.GetRequiredService<TrustRegistry>(), new DurableInboxReplayPolicy(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => new FederationMtls(federation.Mtls, sp.GetRequiredService<TimeProvider>()));
        var clientCertificate = FederationMtls.LoadClientCertificate(federation.Mtls);
        var transport = services.AddHttpClient<IFederationTransport, HttpFederationTransport>(client => client.Timeout = TimeSpan.FromSeconds(30));
        var grantClient = services.AddHttpClient(NodeGrantTokenSource.ClientName, client => client.Timeout = TimeSpan.FromSeconds(10));
        if (clientCertificate is not null)
        {
            foreach (var peerClient in new[] { transport, grantClient })
            {
                peerClient.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
                {
                    SslOptions = new System.Net.Security.SslClientAuthenticationOptions { ClientCertificates = [clientCertificate] },
                });
            }
        }

        if (federation.Mtls.Required)
        {
            // Ask every HTTPS client for a certificate; trust is decided by FederationMtls on the federation
            // endpoint (custom CA bundle), so Kestrel's system-store validation is bypassed here only.
            builder.WebHost.ConfigureKestrel(kestrel => kestrel.ConfigureHttpsDefaults(https =>
            {
                https.ClientCertificateMode = Microsoft.AspNetCore.Server.Kestrel.Https.ClientCertificateMode.AllowCertificate;
                https.ClientCertificateValidation = (_, _, _) => true;
            }));
        }
        services.AddSingleton<MessageDispatcher>();
        if (HostOf(builder) == VntiHost.Integration)
        {
            // Only Integration sends: Main writes the outbox in its transaction and never calls another country.
            services.AddVntiKafka(configuration, deploymentId);
            services.AddSingleton(sp =>
            {
                IReadOnlyList<ISessionFactory> stores = primaryStore == StoreKind.Home
                    ? [sp.GetRequiredService<ISessionFactory>(), sp.GetRequiredKeyedService<ISessionFactory>(VaultStoreKey)]
                    : [sp.GetRequiredService<ISessionFactory>()];
                return new OutboxRelay(stores, sp.GetRequiredService<MessageDispatcher>(), sp.GetRequiredService<IFederationTransport>(), sp.GetRequiredService<EnvelopeSigner>(), federation, deploymentId, sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<OutboxRelay>>(), sp.GetService<Vnti.Api.Common.Messaging.KafkaLocalPublisher>());
            });
            if (configuration.GetValue("Federation:RelayEnabled", true))
            {
                services.AddHostedService(sp => sp.GetRequiredService<OutboxRelay>());
            }
        }

        var retention = configuration.GetSection("Retention").Get<RetentionOptions>() ?? new RetentionOptions();
        services.AddSingleton(retention);
        if (RunsScheduledWork(builder) && configuration.GetValue("Retention:Enabled", true))
        {
            services.AddHostedService(sp => new RetentionWorker(
                primaryStore == StoreKind.Home
                    ? [sp.GetRequiredService<ISessionFactory>(), sp.GetRequiredKeyedService<ISessionFactory>(VaultStoreKey)]
                    : [sp.GetRequiredService<ISessionFactory>()],
                sp.GetRequiredService<IServiceScopeFactory>(),
                retention,
                TimeSpan.FromMinutes(configuration.GetValue("Retention:IntervalMinutes", 60)),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<RetentionWorker>>()));
        }
    }

    private static VntiHost HostOf(WebApplicationBuilder builder) => (VntiHost)builder.Host.Properties[typeof(VntiHost)];

    // Scheduled jobs and retention run in Main only; Federation:RelayEnabled=false keeps a host passive (tests, tooling).
    private static bool RunsScheduledWork(WebApplicationBuilder builder) =>
        HostOf(builder) == VntiHost.Main && builder.Configuration.GetValue("Federation:RelayEnabled", true);

    private static void AddCountrySettings(IServiceCollection services, string? countryCode)
    {
        services.AddSingleton<Vnti.Infra.Services.Settings.CountrySettingsCache>();
        services.AddSingleton<Vnti.Infra.Services.Settings.CountryDays>();
        services.AddScoped(sp => new Vnti.Infra.Services.Settings.SvcCountrySettings(
            sp.GetRequiredService<UnitOfWork>(), sp.GetRequiredService<SvcAudit>(), sp.GetRequiredService<Vnti.Infra.Services.Settings.CountrySettingsCache>(), sp.GetRequiredService<TimeProvider>(), countryCode));
    }

    // Staff administration works on the deployment's primary store (node, or home for platform staff).
    private static SvcStaffAccounts StaffAccounts(IServiceProvider sp, string? countryCode) => new(
        sp.GetRequiredService<UnitOfWork>(),
        sp.GetRequiredService<SvcAudit>(),
        sp.GetRequiredService<PasswordHasher>(),
        sp.GetRequiredService<INotificationProvider>(),
        sp.GetRequiredService<TimeProvider>(),
        countryCode,
        sp.GetRequiredService<SvcAccountAuth>());

    /// <summary>
    /// The provider ports (ADR-044): every adapter to an outside system runs in the country's Business host
    /// (Vnti.Business.&lt;Country&gt;), reached over gRPC at Business:Address with the country's key Business:ApiKey.
    /// Each call applies the adapter settings in force (FR-ADM-001) and is counted for integration health (FR-INT-007).
    /// </summary>
    private static void AddProviders(WebApplicationBuilder builder, StoreKind primaryStore)
    {
        var configuration = builder.Configuration;
        var services = builder.Services;
        var address = configuration["Business:Address"] is { Length: > 0 } configured
            ? new Uri(configured)
            : builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing")
                ? new Uri("http://localhost:5500")
                : throw new InvalidOperationException("Business:Address is required: the country's Business host (ADR-044).");
        services.AddSingleton<AdapterHealthRecorder>();
        services.AddSingleton(new BusinessClientOptions(primaryStore == StoreKind.Home ? "home" : "node", configuration["Business:ApiKey"]));
        services.AddSingleton(sp => new BusinessCalls(sp.GetRequiredService<BusinessClientOptions>(), sp.GetRequiredService<AdapterRegistry>(), sp.GetRequiredService<AdapterHealthRecorder>(), sp.GetService<AdapterSettingsCache>()));

        void Client<TClient>()
            where TClient : class =>
            services.AddGrpcClient<TClient>(grpc => grpc.Address = address)
                .ConfigureChannel(channel => channel.MaxSendMessageSize = 16 * 1024 * 1024);

        Client<Vnti.Contracts.Business.V1.Screening.ScreeningClient>();
        Client<Vnti.Contracts.Business.V1.Sltd.SltdClient>();
        Client<Vnti.Contracts.Business.V1.BorderSystem.BorderSystemClient>();
        Client<Vnti.Contracts.Business.V1.NationalAuthorisation.NationalAuthorisationClient>();
        Client<Vnti.Contracts.Business.V1.IdentitySessions.IdentitySessionsClient>();
        Client<Vnti.Contracts.Business.V1.Payments.PaymentsClient>();
        Client<Vnti.Contracts.Business.V1.IdentityVerification.IdentityVerificationClient>();
        Client<Vnti.Contracts.Business.V1.Notifications.NotificationsClient>();
        Client<Vnti.Contracts.Business.V1.FinancialEvidence.FinancialEvidenceClient>();
        Client<Vnti.Contracts.Business.V1.CardPrint.CardPrintClient>();
        Client<Vnti.Contracts.Business.V1.ResidencePermits.ResidencePermitsClient>();
        services.AddTransient<IScreeningProvider, BusinessScreeningClient>();
        services.AddTransient<ISltdProvider, BusinessSltdClient>();
        services.AddTransient<IBorderSystemProvider, BusinessBorderSystemClient>();
        services.AddTransient<INationalAuthorisationProvider, BusinessNationalAuthorisationClient>();
        services.AddTransient<IIdentitySessionProvider, BusinessIdentitySessionClient>();
        services.AddTransient<IPaymentProvider, BusinessPaymentClient>();
        services.AddTransient<IIdentityVerificationProvider, BusinessIdentityVerificationClient>();
        services.AddTransient<INotificationProvider, BusinessNotificationClient>();
        services.AddTransient<IFinancialEvidenceProvider, BusinessFinancialEvidenceClient>();
        services.AddTransient<ICardPrintProvider, BusinessCardPrintClient>();
        services.AddTransient<IResidencePermitRegistry, BusinessResidencePermitClient>();
    }

    private static FieldProtector CreateFieldProtector(IConfiguration configuration, IWebHostEnvironment environment, string section)
    {
        var keys = configuration.GetSection($"Crypto:{section}");
        var keyId = keys["KeyId"];
        var fieldKey = keys["FieldKey"];
        var lookupKey = keys["LookupKey"];
        if (!string.IsNullOrWhiteSpace(keyId) && !string.IsNullOrWhiteSpace(fieldKey) && !string.IsNullOrWhiteSpace(lookupKey))
        {
            return FieldProtector.FromBase64(keyId, fieldKey, lookupKey);
        }

        RequireEphemeral(environment, $"Crypto:{section}");
        return new FieldProtector("ephemeral", RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32));
    }

    /// <summary>ADR-037: the node's key for sealed answers; its key id is the RFC 7638 thumbprint, as in the node's trust entry.</summary>
    private static Vnti.Infra.Services.Applications.NodeAnswerKey LoadAnswerKey(string? pemPath)
    {
        if (string.IsNullOrWhiteSpace(pemPath))
        {
            return new Vnti.Infra.Services.Applications.NodeAnswerKey(null, null);
        }

        var key = System.Security.Cryptography.ECDiffieHellman.Create();
        key.ImportFromPem(File.ReadAllText(pemPath));
        var q = key.ExportParameters(false).Q;
        var jwk = new JsonWebKey { Kty = JsonWebAlgorithmsKeyTypes.EllipticCurve, Crv = "P-256", X = Base64UrlEncoder.Encode(q.X), Y = Base64UrlEncoder.Encode(q.Y) };
        return new Vnti.Infra.Services.Applications.NodeAnswerKey(key, Base64UrlEncoder.Encode(jwk.ComputeJwkThumbprint()));
    }

    private static ECDsa LoadPublicKey(string pemPath)
    {
        var key = ECDsa.Create();
        key.ImportFromPem(File.ReadAllText(pemPath));
        return key;
    }

    private static string RequireEphemeral(IWebHostEnvironment environment, string setting) =>
        environment.IsEnvironment("Testing")
            ? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            : throw new InvalidOperationException($"{setting} is required; run the dev secrets tool (Platform/Backplane/Vnti.Admin.DevSetup) or provide it from the secret store.");

    /// <summary>The node's ES256 credential key and country CA chain (ADR-027). Required outside Testing.</summary>
    private static IssuerCertificate CreateIssuerCertificate(IConfiguration configuration, IWebHostEnvironment environment, string credentialIssuer, TimeProvider timeProvider)
    {
        var keyPath = configuration["Credentials:EcSigningKeyPemPath"];
        var chainPath = configuration["Credentials:CertificateChainPemPath"];
        if (!string.IsNullOrWhiteSpace(keyPath) && !string.IsNullOrWhiteSpace(chainPath))
        {
            return IssuerCertificate.Load(keyPath, chainPath);
        }

        return environment.IsEnvironment("Testing")
            ? IssuerCertificate.CreateEphemeral(credentialIssuer, timeProvider)
            : throw new InvalidOperationException("Credentials:EcSigningKeyPemPath and Credentials:CertificateChainPemPath are required; run the dev secrets tool or issue the node certificate from the country credential CA (Vnti.Admin trust issue-cert).");
    }

    internal static SigningKeyRing CreateKeyRing(string? pemPath, IWebHostEnvironment environment, TimeSpan retention, TimeProvider timeProvider, bool allowEphemeralInDevelopment)
    {
        if (!string.IsNullOrWhiteSpace(pemPath))
        {
            var rsa = RSA.Create();
            rsa.ImportFromPem(File.ReadAllText(pemPath));
            return new SigningKeyRing(rsa, retention, timeProvider);
        }

        // Keys that exist in memory only are allowed for tests, and for access tokens in development.
        if (environment.IsEnvironment("Testing") || (allowEphemeralInDevelopment && environment.IsDevelopment()))
        {
            return SigningKeyRing.CreateEphemeral(retention, timeProvider);
        }

        throw new InvalidOperationException("A signing key PEM path is required here; run the dev secrets tool or provide the key from the secret store.");
    }
}

/// <summary>Loads the trust bundle before the host starts serving (ADR-002). Missing bundle: allowed only in Testing.</summary>
/// <summary>The trust bundle's X.509 anchors, for services that cannot reference the federation library.</summary>
public sealed class TrustRegistryCertificateRoots(TrustRegistry registry) : ICertificateRoots
{
    public IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2> For(string authority, string purpose) => registry.CertificateRootsFor(authority, purpose);

    public IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2> For(string purpose) => registry.CertificateRootsFor(purpose).Select(r => r.Root).ToList();
}

/// <summary>The member directory (ADR-031) read from the signed trust bundle.</summary>
public sealed class TrustRegistryMemberDirectory(TrustRegistry registry) : IMemberDirectory
{
    public IReadOnlyList<string> HomeServices() => registry.Deployments().Where(Deployments.IsHome).ToList();

    public IReadOnlyList<string> Nodes() => registry.Deployments().Where(Deployments.IsNode).ToList();

    public AnswerKey? AnswerKeyFor(string country)
    {
        var deployment = Deployments.Node(country.ToUpperInvariant());
        var key = registry.EncryptionKeyFor(deployment);
        var entry = registry.SignedEntryFor(deployment);
        if (key?.Kid is null || entry is null)
        {
            return null;
        }

        var jwk = new System.Text.Json.Nodes.JsonObject { ["kty"] = key.Kty, ["crv"] = key.Crv, ["x"] = key.X, ["y"] = key.Y, ["use"] = key.Use, ["alg"] = key.Alg, ["kid"] = key.Kid };
        return new AnswerKey(country.ToUpperInvariant(), key.Kid, jwk.ToJsonString(), entry);
    }
}

/// <summary>This deployment's federation signing credentials, shared by envelopes and attestations.</summary>
public sealed record FederationSigningKey(SigningCredentials Credentials);

/// <summary>Adapts the federation library's attestations to the application port.</summary>
public sealed class SourceAttestations(AttestationService service) : ISourceAttestations
{
    public string Sign(string audience, Guid requestId, System.Text.Json.JsonElement body) => service.Sign(audience, requestId.ToString("N"), body);

    public async Task<AttestationCheck> VerifyAsync(string attestation, string issuer, Guid requestId)
    {
        var (body, problem) = await service.VerifyAsync(attestation, issuer, requestId.ToString("N"));
        return new AttestationCheck(body is not null, body, problem);
    }
}

/// <summary>
/// Loads the trust bundle at start (the host does not serve before it is loaded) and reloads it when the
/// file changes, so key rotation and revocation take effect without a restart. A bundle that fails to
/// parse is logged and the previous state stays in force.
/// </summary>
public sealed partial class TrustBundleLoader(TrustRegistry registry, string path, string pinnedRootsPath, TimeSpan reloadInterval, IWebHostEnvironment environment, ILogger<TrustBundleLoader> logger) : IHostedService, IDisposable
{
    private CancellationTokenSource? _stopping = new();
    private string? _loadedHash;
    private Task? _loop;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            if (environment.IsEnvironment("Testing"))
            {
                return;
            }

            throw new InvalidOperationException("Federation:TrustBundlePath is required.");
        }

        if (!string.IsNullOrWhiteSpace(pinnedRootsPath))
        {
            TrustBundle.Parse(await File.ReadAllTextAsync(pinnedRootsPath, cancellationToken)).PinRootsInto(registry);
        }

        await LoadAsync(cancellationToken);
        if (reloadInterval > TimeSpan.Zero)
        {
            _loop = ReloadLoopAsync(_stopping?.Token ?? new CancellationToken(canceled: true));
        }
    }

    /// <summary>Reads the bundle and applies it when its content changed. Public for tests.</summary>
    public async Task<bool> LoadAsync(CancellationToken cancellationToken)
    {
        var json = await File.ReadAllTextAsync(path, cancellationToken);
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(json)));
        if (hash == _loadedHash)
        {
            return false;
        }

        var bundle = TrustBundle.Parse(json);
        var problems = await bundle.LoadIntoAsync(registry, pinRoots: string.IsNullOrWhiteSpace(pinnedRootsPath));
        foreach (var problem in problems)
        {
            LogRejected(logger, problem);
        }

        _loadedHash = hash;
        LogLoaded(logger, bundle.Entries.Count, bundle.Revocations?.Count ?? 0);
        return true;
    }

    private async Task ReloadLoopAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(reloadInterval, stoppingToken);
                await LoadAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                LogReloadFailed(logger, e);
            }
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // The host may dispose the service while it stops it: whoever takes the source is the only one to use it.
        using var stopping = Interlocked.Exchange(ref _stopping, null);
        if (stopping is null)
        {
            return;
        }

        await stopping.CancelAsync();
        if (_loop is not null)
        {
            await _loop.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    public void Dispose() => Interlocked.Exchange(ref _stopping, null)?.Dispose();

    [LoggerMessage(Level = LogLevel.Information, Message = "Trust bundle loaded: {Entries} entries, {Revocations} revocations")]
    private static partial void LogLoaded(ILogger logger, int entries, int revocations);

    [LoggerMessage(Level = LogLevel.Error, Message = "Trust bundle reload failed; the previous trust state stays in force")]
    private static partial void LogReloadFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Trust entry rejected: {Problem}")]
    private static partial void LogRejected(ILogger logger, string problem);
}
