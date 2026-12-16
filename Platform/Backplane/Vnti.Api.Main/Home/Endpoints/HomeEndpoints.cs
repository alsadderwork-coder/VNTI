using System.Security.Claims;
using Vnti.Api.Common;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Audit;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Security;
using Vnti.Di;
using Vnti.Infra.Integration;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Cards;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Api.Main.Home.Endpoints;

public sealed record ConsentRequest(bool ConsentGiven);

public sealed record EmployerRequest(EmployerV1? Employer);

public sealed record RegisterRequest(string Email, string Password, string? DisplayName, string? Language = null);

public sealed record LanguageRequest(string Language);

public sealed record VerifyEmailRequest(string Email, string Code);

public sealed record EmailRequest(string Email);

public sealed record SignInRequest(string Email, string Password);

public sealed record RefreshRequest(string RefreshToken);

/// <summary>Face is required; fingerprint and iris are optional captures where the provider offers them (FR-BIO-002).</summary>
public sealed record VerifyIdentityRequest(string FaceToken, string? FingerprintToken = null, string? IrisToken = null, ChipDataInput? Chip = null)
{
    public Vnti.Core.Services.Providers.ChipReadData? ChipData() => Chip is null ? null : new(Chip.Sod, Chip.DataGroups ?? new Dictionary<int, string>());

    public IReadOnlyList<Vnti.Core.Services.Providers.BiometricCapture> AdditionalCaptures() =>
    [
        .. FingerprintToken is { Length: > 0 } f ? [new Vnti.Core.Services.Providers.BiometricCapture(Vnti.Core.Services.Providers.BiometricModalities.Fingerprint, f)] : Array.Empty<Vnti.Core.Services.Providers.BiometricCapture>(),
        .. IrisToken is { Length: > 0 } i ? [new Vnti.Core.Services.Providers.BiometricCapture(Vnti.Core.Services.Providers.BiometricModalities.Iris, i)] : Array.Empty<Vnti.Core.Services.Providers.BiometricCapture>(),
    ];
}

/// <summary>EF.SOD and data groups (base64) read from the passport chip by the traveller app (ADR-027).</summary>
public sealed record ChipDataInput(string Sod, Dictionary<int, string>? DataGroups);

public sealed record RespondRequest(Guid InformationRequestId, string Response);

public sealed record ReconsiderationInput(string Grounds);

public sealed record DecideDataRequest(bool Approve, string Note);

public sealed record ResolveDuplicateRequest(bool Duplicate, string Reason);

public sealed record ImportTrustAnchorRequest(string IssuingCountry, string Certificate, string Source);

public sealed record WithdrawTrustAnchorRequest(string Reason);

public sealed record ImportCrlRequest(string Crl);

/// <summary>Platform Home HTTP API: traveller self-service and platform staff work.</summary>
public static class HomeEndpoints
{
    public static void MapHomeEndpoints(this WebApplication app)
    {
        // Sign-in page branding (ADR-039), anonymous.
        app.MapPublicBranding();

        // Traveller accounts (vault).
        var auth = app.MapGroup("/auth/v1").AllowAnonymous().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);
        auth.MapPost("/register", async (RegisterRequest request, SvcTravellerAccounts svc, CancellationToken ct) =>
        {
            await svc.RegisterAsync(request.Email, request.Password, request.DisplayName ?? string.Empty, request.Language, ct);
            return Results.Accepted(value: new { next = "verify-email" });
        });
        auth.MapPost("/verify-email", async (VerifyEmailRequest request, SvcTravellerAccounts svc, CancellationToken ct) =>
            await svc.VerifyEmailAsync(request.Email, request.Code, ct) ? Results.NoContent() : Results.BadRequest(new { error = "code not valid" }));
        auth.MapPost("/resend-code", async (EmailRequest request, SvcTravellerAccounts svc, CancellationToken ct) =>
        {
            await svc.ResendCodeAsync(request.Email, ct);
            return Results.Accepted();
        });
        auth.MapPost("/login", async (SignInRequest request, [FromKeyedServices(DependencyRegister.VaultStoreKey)] SvcAccountAuth svc, CancellationToken ct) =>
            ApiPipeline.ToSignInResponse(await svc.SignInAsync(request.Email, request.Password, AccountKind.Traveller, ct)));
        auth.MapPost("/refresh", async (RefreshRequest request, [FromKeyedServices(DependencyRegister.VaultStoreKey)] SvcAccountAuth svc, CancellationToken ct) =>
            ApiPipeline.ToSignInResponse(await svc.RefreshAsync(request.RefreshToken, ct)));
        auth.MapPost("/logout", async (RefreshRequest request, [FromKeyedServices(DependencyRegister.VaultStoreKey)] SvcAccountAuth svc, CancellationToken ct) =>
        {
            await svc.SignOutAsync(request.RefreshToken, ct);
            return Results.NoContent();
        });

        // Platform staff accounts (home store).
        auth.MapPost("/platform/login", async (SignInRequest request, SvcAccountAuth svc, CancellationToken ct) =>
            ApiPipeline.ToSignInResponse(await svc.SignInAsync(request.Email, request.Password, AccountKind.Platform, ct)));
        auth.MapPost("/platform/refresh", async (RefreshRequest request, SvcAccountAuth svc, CancellationToken ct) =>
            ApiPipeline.ToSignInResponse(await svc.RefreshAsync(request.RefreshToken, ct)));

        // FR-CRE-012: carrier fallbacks are public, and served by the home so they stay readable when a node is down.
        app.MapGet("/carrier-policies", async (SvcCatalogue svc, CancellationToken ct) => Results.Ok(await svc.CarrierPoliciesAsync(ct)))
            .AllowAnonymous().WithUnitOfWork();

        // ADR-028: participation tier, home attestation offer and fast-track lanes of each country; public.
        app.MapGet("/country-profiles", async (SvcCatalogue svc, CancellationToken ct) => Results.Ok(await svc.CountryProfilesAsync(ct)))
            .AllowAnonymous().WithUnitOfWork();

        // ADR-027: the credential issuers of the participating countries and their pinned credential CAs, for wallets
        // that do not pin them in their build (the pilot app). Public data; the issuer URLs come from configuration.
        app.MapGet("/wallet/trust-anchors", (IConfiguration configuration, Vnti.Infra.Security.Tokens.ICertificateRoots roots) =>
            Results.Ok(new
            {
                issuers = configuration.GetSection("Wallet:CredentialIssuers").GetChildren()
                    .Select(c => new
                    {
                        country = c.Key.ToUpperInvariant(),
                        credentialIssuer = c.Value!.TrimEnd('/'),
                        certificates = roots.For(c.Key.ToUpperInvariant(), Vnti.Infra.Security.Tokens.CertificatePurposeNames.Credential).Select(r => Convert.ToBase64String(r.RawData)).ToList(),
                    })
                    .Where(i => i.certificates.Count > 0)
                    .ToList(),
            })).AllowAnonymous();

        // ADR-027 decision 7: the home service as wallet provider. Anonymous: the device proves itself with key attestation.
        app.MapPost("/wallet/provider/challenge", (SvcWalletProvider svc, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { challenge = svc.Challenge() });
        }).AllowAnonymous().RequireRateLimiting(DependencyRegister.SignInRateLimit);
        app.MapPost("/wallet/provider/attestations", async (WalletAttestationRequest request, SvcWalletProvider svc, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await svc.AttestAsync(request, ct));
        }).AllowAnonymous().RequireRateLimiting(DependencyRegister.SignInRateLimit);

        // Public catalogue mirror.
        app.MapGet("/catalogue", async (SvcCatalogue svc, CancellationToken ct) => Results.Ok(await svc.ListCurrentAsync(ct)))
            .AllowAnonymous().WithUnitOfWork();

        // ADR-037: each destination node's key for sealed answers, with its root-signed entry so the app can check it,
        // and whether this country sends answers sealed only. Public data.
        app.MapGet("/answer-keys", (HomeSettings settings, IMemberDirectory directory) => Results.Ok(new
        {
            sealedAnswers = settings.SealedAnswers,
            keys = directory.Nodes().Select(Deployments.CountryOf).OfType<string>().Select(directory.AnswerKeyFor).OfType<AnswerKey>()
                .Select(k => new { country = k.Country, keyId = k.KeyId, jwk = System.Text.Json.Nodes.JsonNode.Parse(k.Jwk), signedEntry = k.SignedEntry }),
        })).AllowAnonymous();

        auth.MapAcceptInvitation("/platform/accept-invitation");

        var traveller = app.MapGroup("/api/traveller").WithUnitOfWork();
        traveller.MapGet("/profile", async (ClaimsPrincipal user, SvcProfile svc, CancellationToken ct) => Results.Ok(await svc.GetAsync(user.AccountId(), ct)))
            .RequirePermission(Permissions.ProfileSelf);

        // Financial evidence (FR-FIN): the document stays in the vault; destinations receive assertions only.
        traveller.MapPut("/language", async (LanguageRequest request, ClaimsPrincipal user, SvcTravellerAccounts svc, CancellationToken ct) =>
        {
            await svc.SetLanguageAsync(user.AccountId(), request.Language, ct);
            return Results.NoContent();
        })
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapGet("/financial", async (ClaimsPrincipal user, SvcFinancialEvidence svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(user.AccountId(), ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/financial/documents", async (FinancialUpload upload, ClaimsPrincipal user, SvcFinancialEvidence svc, CancellationToken ct) =>
            Results.Ok(await svc.UploadAsync(user.AccountId(), upload, ct)))
            .RequirePermission(Permissions.ProfileSelf);
        // ADR-041: trips the traveller declares (no mailbox access) and the destination's pre-travel answer.
        traveller.MapGet("/trips", async (ClaimsPrincipal user, SvcTrips svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(user.AccountId(), ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/trips", async (TripInput input, ClaimsPrincipal user, SvcTrips svc, CancellationToken ct) => Results.Ok(await svc.DeclareAsync(user.AccountId(), input, ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapDelete("/trips/{id:guid}", async (Guid id, ClaimsPrincipal user, SvcTrips svc, CancellationToken ct) =>
        {
            await svc.CancelAsync(user.AccountId(), id, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ProfileSelf);

        // ADR-040: documents for one destination's service, sent only with that application.
        traveller.MapGet("/attachments", async (Guid? draftId, bool? sent, ClaimsPrincipal user, SvcAttachments svc, CancellationToken ct) =>
            Results.Ok(await svc.ListAsync(user.AccountId(), draftId, ct, sent == true)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/attachments", async (AttachmentUpload upload, ClaimsPrincipal user, SvcAttachments svc, CancellationToken ct) =>
            Results.Ok(await svc.UploadAsync(user.AccountId(), upload, ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapDelete("/attachments/{id:guid}", async (Guid id, ClaimsPrincipal user, SvcAttachments svc, CancellationToken ct) =>
        {
            await svc.DeleteAsync(user.AccountId(), id, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/financial/open-banking", async (OpenBankingInput input, ClaimsPrincipal user, SvcFinancialEvidence svc, CancellationToken ct) =>
            Results.Ok(await svc.ConnectOpenBankingAsync(user.AccountId(), input, ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapDelete("/financial/{id:guid}", async (Guid id, ClaimsPrincipal user, SvcFinancialEvidence svc, CancellationToken ct) =>
        {
            await svc.DeleteAsync(user.AccountId(), id, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ProfileSelf);
        traveller.MapPut("/profile/personal", async (PersonalDetails details, ClaimsPrincipal user, SvcProfile svc, CancellationToken ct) =>
        {
            await svc.UpdatePersonalAsync(user.AccountId(), details, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ProfileSelf);
        traveller.MapPut("/profile/names", async (IReadOnlyList<NameInput> names, ClaimsPrincipal user, SvcProfile svc, CancellationToken ct) =>
            Results.Ok(await svc.SetNamesAsync(user.AccountId(), names, ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapGet("/document-types", (SvcProfile svc) => Results.Ok(svc.DocumentTypes))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/profile/documents", async (DocumentInput input, ClaimsPrincipal user, SvcProfile svc, CancellationToken ct) =>
            Results.Ok(await svc.AddDocumentAsync(user.AccountId(), input, ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapGet("/profile/continuity", async (ClaimsPrincipal user, SvcProfile svc, CancellationToken ct) => Results.Ok(await svc.ContinuityCasesAsync(user.AccountId(), ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/profile/continuity", async (ContinuityRequestInput input, ClaimsPrincipal user, SvcProfile svc, CancellationToken ct) => Results.Ok(await svc.RequestContinuityAsync(user.AccountId(), input, ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/profile/continuity/withdraw", async (ClaimsPrincipal user, SvcProfile svc, CancellationToken ct) =>
        {
            await svc.WithdrawContinuityAsync(user.AccountId(), ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/profile/verify-identity", async (VerifyIdentityRequest input, ClaimsPrincipal user, SvcProfile svc, CancellationToken ct) =>
            Results.Ok(await svc.VerifyIdentityAsync(user.AccountId(), input.FaceToken, ct, input.AdditionalCaptures(), input.ChipData())))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapGet("/applications", async (ClaimsPrincipal user, SvcSubmissions svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(user.AccountId(), ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/submissions", async (SubmissionInput input, ClaimsPrincipal user, SvcSubmissions svc, CancellationToken ct) =>
            Results.Ok(await svc.SubmitAsync(user.AccountId(), input, ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/applications/{id:guid}/response", async (Guid id, RespondRequest input, ClaimsPrincipal user, SvcSubmissions svc, CancellationToken ct) =>
        {
            await svc.RespondAsync(user.AccountId(), id, input.InformationRequestId, input.Response, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/applications/{id:guid}/withdraw", async (Guid id, ClaimsPrincipal user, SvcSubmissions svc, CancellationToken ct) =>
        {
            await svc.WithdrawAsync(user.AccountId(), id, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/applications/{id:guid}/reconsideration", async (Guid id, ReconsiderationInput input, ClaimsPrincipal user, SvcSubmissions svc, CancellationToken ct) =>
        {
            await svc.RequestReconsiderationAsync(user.AccountId(), id, input.Grounds, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ProfileSelf);
        // ADR-028: one-step renewal, lost device, combined card, employer and home-country attestation.
        traveller.MapPost("/applications/{id:guid}/renew", async (Guid id, ConsentRequest input, ClaimsPrincipal user, SvcSubmissions svc, CancellationToken ct) =>
            Results.Ok(await svc.RenewAsync(user.AccountId(), id, input.ConsentGiven, ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/wallet/reset", async (ClaimsPrincipal user, SvcSubmissions svc, CancellationToken ct) =>
            Results.Ok(new { destinations = await svc.ResetWalletAsync(user.AccountId(), ct) }))
            .RequirePermission(Permissions.ProfileSelf);
        // ADR-035: the wallet card adds the home-issued card number and the physical print orders, read fresh from the bureau.
        traveller.MapGet("/card", async (ClaimsPrincipal user, SvcSubmissions svc, SvcProfile profiles, SvcCards cards, CancellationToken ct) =>
        {
            var combined = await svc.CardAsync(user.AccountId(), ct);
            var travellerId = (await profiles.GetTravellerAsync(user.AccountId(), ct)).Id;
            await cards.RefreshOrdersAsync(travellerId, ct);
            return Results.Ok(combined with { Card = await cards.ViewAsync(travellerId, ct) });
        }).RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/card/reprint", async (ClaimsPrincipal user, SvcCards cards, CancellationToken ct) => Results.Ok(await cards.ReprintAsync(user.AccountId(), ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapGet("/profile/employer", async (ClaimsPrincipal user, SvcProfile profiles, SvcSubmissions svc, CancellationToken ct) =>
            Results.Ok(new EmployerRequest(svc.GetEmployer(await profiles.GetTravellerAsync(user.AccountId(), ct)))))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapPut("/profile/employer", async (EmployerRequest input, ClaimsPrincipal user, SvcSubmissions svc, CancellationToken ct) =>
            Results.Ok(new { informed = await svc.UpdateEmployerAsync(user.AccountId(), input.Employer, ct) }))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapGet("/home-attestations", async (ClaimsPrincipal user, SvcHomeAttestationRequests svc, CancellationToken ct) =>
            Results.Ok(new { offer = await svc.OfferAsync(user.AccountId(), ct), requests = await svc.ListAsync(user.AccountId(), ct) }))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/home-attestations", async (ConsentRequest input, ClaimsPrincipal user, SvcHomeAttestationRequests svc, CancellationToken ct) =>
            Results.Ok(await svc.RequestAsync(user.AccountId(), input.ConsentGiven, ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/applications/{id:guid}/relink", async (Guid id, ClaimsPrincipal user, SvcSubmissions svc, CancellationToken ct) =>
        {
            await svc.RelinkAsync(user.AccountId(), id, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ProfileSelf);

        traveller.MapPost("/applications/{id:guid}/wallet-code", async (Guid id, ClaimsPrincipal user, SvcWalletSignIn svc, CancellationToken ct) =>
        {
            await svc.SendTxCodeAsync(user.AccountId(), id, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ProfileSelf).RequireRateLimiting(DependencyRegister.SignInRateLimit);

        // ADR-027: the traveller approves a wallet's authorisation request at a destination node.
        traveller.MapPost("/wallet/approve", async (WalletApproval input, ClaimsPrincipal user, SvcWalletSignIn svc, CancellationToken ct) =>
            Results.Ok(await svc.ApproveAsync(user.AccountId(), input, ct)))
            .RequirePermission(Permissions.ProfileSelf);

        traveller.MapGet("/data-export", async (ClaimsPrincipal user, SvcDataRights svc, CancellationToken ct) => Results.Ok(await svc.ExportAsync(user.AccountId(), ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapGet("/disclosures", async (ClaimsPrincipal user, SvcDisclosureLog svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(user.AccountId(), ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapGet("/data-requests", async (ClaimsPrincipal user, SvcDataRights svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(user.AccountId(), ct)))
            .RequirePermission(Permissions.ProfileSelf);
        traveller.MapPost("/data-requests", async (DataRequestInput input, ClaimsPrincipal user, SvcDataRights svc, CancellationToken ct) => Results.Ok(await svc.CreateAsync(user.AccountId(), input, ct)))
            .RequirePermission(Permissions.ProfileSelf);

        var platform = app.MapGroup("/api/platform").WithUnitOfWork();
        platform.MapGet("/data-requests", async (bool? openOnly, ClaimsPrincipal user, SvcDataRights svc, CancellationToken ct) =>
            Results.Ok(await svc.ReviewListAsync(openOnly ?? true, user.Subject(), ct)))
            .RequirePermission(Permissions.DataRequestsDecide);
        platform.MapPost("/data-requests/{id:guid}/decide", async (Guid id, DecideDataRequest input, ClaimsPrincipal user, SvcDataRights svc, CancellationToken ct) =>
        {
            await svc.DecideAsync(id, input.Approve, input.Note, user.Subject(), ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.DataRequestsDecide);
        platform.MapGet("/duplicates", async (bool? openOnly, ClaimsPrincipal user, SvcDuplicateReview svc, CancellationToken ct) =>
            Results.Ok(await svc.ListAsync(openOnly ?? true, user.Subject(), ct)))
            .RequirePermission(Permissions.DuplicateReview);
        platform.MapPost("/duplicates/{id:guid}/resolve", async (Guid id, ResolveDuplicateRequest input, ClaimsPrincipal user, SvcDuplicateReview svc, CancellationToken ct) =>
        {
            await svc.ResolveAsync(id, input.Duplicate, input.Reason, user.Subject(), ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.DuplicateReview);
        // Identity continuity (FR-ID-011) is decided by the same reviewers as duplicates: both are identity reviews.
        platform.MapGet("/continuity", async (bool? openOnly, ClaimsPrincipal user, SvcProfile svc, CancellationToken ct) =>
            Results.Ok(await svc.ContinuityReviewAsync(openOnly ?? true, user.Subject(), ct)))
            .RequirePermission(Permissions.DuplicateReview);
        platform.MapPost("/continuity/{id:guid}/decide", async (Guid id, DecideDataRequest input, ClaimsPrincipal user, SvcProfile svc, CancellationToken ct) =>
        {
            await svc.DecideContinuityAsync(id, input.Approve, input.Note, user.Subject(), ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.DuplicateReview);
        platform.MapGet("/audit/head", async (ISvcAudit audit, CancellationToken ct) => Results.Ok(await audit.GetHeadAsync(ct)))
            .RequirePermission(Permissions.AuditRead);
        platform.MapGet("/audit/verify", async (ISvcAudit audit, [FromKeyedServices(DependencyRegister.VaultStoreKey)] Vnti.Infra.Services.Audit.SvcAudit vaultAudit, CancellationToken ct) =>
            Results.Ok(new { home = await audit.VerifyAsync(ct), vault = await vaultAudit.VerifyAsync(ct) }))
            .RequirePermission(Permissions.AuditRead);
        platform.MapGet("/me", async (ClaimsPrincipal user, SvcAccountAuth svc, CancellationToken ct) =>
            await svc.GetAsync(user.AccountId(), ct) is { } account ? Results.Ok(account) : Results.NotFound())
            .RequirePermission(Permissions.PlatformStaff);

        // Integration adapter declarations of this deployment (FR-INT-003).
        platform.MapGet("/integrations", (Vnti.Infra.Integration.AdapterRegistry adapters) => Results.Ok(adapters.Declarations))
            .RequirePermission(Permissions.PlatformStaff);
        // FR-INT-007: health of each outbound adapter of this deployment, from recorded call outcomes.
        platform.MapGet("/integrations/health", async (Vnti.Infra.Integration.AdapterRegistry adapters, Vnti.Infra.Integration.AdapterHealthRecorder health, CancellationToken ct) =>
            Results.Ok(await health.ReadAsync(adapters.Declarations.Where(d => d.Direction == "outbound").Select(d => d.Id), ct))).RequirePermission(Permissions.PlatformStaff);

        // Platform staff administration (FR-ADM-002): platform accounts only, no case content exists here.
        platform.MapStaffAdministration();
        platform.MapAccessAdministration();
        platform.MapProfileReindex();

        // CSCA trust store (FR-ID-016): import by one administrator, approval by a second.
        platform.MapGet("/trust-anchors", async (SvcTrustStore svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(ct)))
            .RequirePermission(Permissions.TrustStoreManage);
        platform.MapPost("/trust-anchors", async (ImportTrustAnchorRequest input, ClaimsPrincipal user, SvcTrustStore svc, CancellationToken ct) =>
            Results.Ok(await svc.ImportAsync(input.IssuingCountry, input.Certificate, input.Source, user.Subject(), ct)))
            .RequirePermission(Permissions.TrustStoreManage);
        platform.MapPost("/trust-anchors/{id:guid}/approve", async (Guid id, ClaimsPrincipal user, SvcTrustStore svc, CancellationToken ct) =>
            Results.Ok(await svc.ApproveAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.TrustStoreManage);
        platform.MapPost("/trust-anchors/{id:guid}/withdraw", async (Guid id, WithdrawTrustAnchorRequest input, ClaimsPrincipal user, SvcTrustStore svc, CancellationToken ct) =>
            Results.Ok(await svc.WithdrawAsync(id, input.Reason, user.Subject(), ct)))
            .RequirePermission(Permissions.TrustStoreManage);
        platform.MapPost("/trust-anchors/{id:guid}/crl", async (Guid id, ImportCrlRequest input, ClaimsPrincipal user, SvcTrustStore svc, CancellationToken ct) =>
            Results.Ok(await svc.ImportCrlAsync(id, input.Crl, user.Subject(), ct)))
            .RequirePermission(Permissions.TrustStoreManage);
    }
}
