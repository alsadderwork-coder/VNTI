using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Notifications;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Seeding;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Services.Workflow;
using Vnti.Core.Services.Catalogue;
using Vnti.Infra.Settings;

namespace Vnti.Api.Main.Node;

public sealed class SeedOptions
{
    public List<SeedAccount> Accounts { get; set; } = [];
    public bool SampleProducts { get; set; }

    /// <summary>
    /// ADR-042: also seed the country pack of the sample file (more products modelled on the country's published entry
    /// rules, lookups, translations and notification templates). Demo stacks only; the tests keep the plain sample.
    /// </summary>
    public bool CountryPack { get; set; }
    public List<SeedVerifier> Verifiers { get; set; } = [];

    /// <summary>ADR-047: the demo credentials this country gave the others and received from them (vnti-admin dev-setup).</summary>
    public string CountryGrantsPath { get; set; } = string.Empty;
}

/// <summary>One demo credential between this country and <paramref name="Country"/>.</summary>
public sealed record SeedCredential(string Country, string ClientId, string ClientSecret, string TotpKey);

public sealed record SeedCountryGrants(IReadOnlyList<SeedCredential> Given, IReadOnlyList<SeedCredential> Received);

public sealed class SeedAccount
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
}

public sealed class SeedVerifier
{
    public string ClientId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ClaimSet { get; set; } = string.Empty;
    public string PublicJwkPath { get; set; } = string.Empty;
}

/// <summary>
/// Seeds a pilot node from configuration: officer accounts, the sample product of this synthetic
/// country, and verifiers. Idempotent; refuses to run in Production. Synthetic data only.
/// </summary>
public sealed class NodeSeeder(IServiceScopeFactory scopes, SeedOptions options, NodeSettings node, IWebHostEnvironment environment, ILogger<NodeSeeder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (environment.IsProduction())
        {
            throw new InvalidOperationException("Seeding is not allowed in Production.");
        }

        using var scope = scopes.CreateScope();
        var services = scope.ServiceProvider;
        var unitOfWork = services.GetRequiredService<UnitOfWork>();
        var auth = services.GetRequiredService<SvcAccountAuth>();
        foreach (var account in options.Accounts)
        {
            var email = SvcAccountAuth.NormaliseEmail(account.Email);
            if (!await unitOfWork.Session.Query<UserAccount>().AnyAsync(a => a.Email == email, cancellationToken))
            {
                await auth.CreateAsync(AccountKind.Officer, account.Email, account.Password, account.Role, account.DisplayName, node.CountryValue, emailVerified: true, cancellationToken);
            }
        }

        await unitOfWork.CommitAsync(cancellationToken);
        await SeedCountryGrantsAsync(services, unitOfWork, cancellationToken);

        // ADR-050: the country's seed files from Vnti.Admin/Data/Seeds, each part applied once and recorded with its checksum.
        foreach (var file in SeedFiles.CountryPacks(SeedFiles.Folder, node.CountryValue))
        {
            var fresh = !await unitOfWork.Session.Query<SeedHistory>().AnyAsync(h => h.FileName == file.FileName, cancellationToken);
            // ADR-069: the demo risk matrices first, so the products' risk steps can name them when they are submitted.
            if (options.SampleProducts || options.CountryPack)
            {
                await ApplyOnceAsync(unitOfWork, file, "risk", () => SeedRiskMatricesAsync(services, unitOfWork, file.Path, cancellationToken), cancellationToken);

                // ADR-072: the lookups next, so the products copy them in from the library when they are submitted.
                await ApplyOnceAsync(unitOfWork, file, "lookups", () => SeedLookupsAsync(services, unitOfWork, file.Path, cancellationToken), cancellationToken);

                // Ahmad 21 Dec 2026: the reusable blocks next, so the products place them instead of repeating their steps.
                await ApplyOnceAsync(unitOfWork, file, "blocks", () => SeedBlocksAsync(services, unitOfWork, file.Path, cancellationToken), cancellationToken);
            }

            if (options.SampleProducts)
            {
                await ApplyOnceAsync(unitOfWork, file, "sample", () => SeedSampleAsync(services, unitOfWork, file.Path, cancellationToken), cancellationToken);
            }

            if (options.CountryPack)
            {
                await ApplyOnceAsync(unitOfWork, file, "pack", () => SeedPackAsync(services, unitOfWork, file.Path, logger, cancellationToken), cancellationToken);
            }

            if (options.SampleProducts || options.CountryPack)
            {
                await RefreshProductsAsync(services, unitOfWork, file, fresh, cancellationToken);
            }
        }

        // ADR-098: lookups added later (the cities) have their own files, so a stack that applied its country pack before gets them too.
        if (options.SampleProducts || options.CountryPack)
        {
            foreach (var file in SeedFiles.Of(SeedFiles.Folder, SeedFiles.Lookups, node.CountryValue))
            {
                await ApplyOnceAsync(unitOfWork, file, "lookups", () => SeedLookupFileAsync(services, unitOfWork, file.Path, cancellationToken), cancellationToken);
            }
        }

        var verification = services.GetRequiredService<SvcVerification>();
        var existing = (await verification.ListAsync(cancellationToken)).Select(v => v.ClientId).ToHashSet();
        foreach (var verifier in options.Verifiers.Where(v => !existing.Contains(v.ClientId) && File.Exists(v.PublicJwkPath)))
        {
            await verification.RegisterAsync(verifier.ClientId, verifier.Name, verifier.ClaimSet, await File.ReadAllTextAsync(verifier.PublicJwkPath, cancellationToken), "seed", cancellationToken);
        }

        await unitOfWork.CommitAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Applies one part of a seed file unless the history already has it. A file changed after it was applied is logged
    /// and left alone (as AMAN reports a changed seed): a new stamped file carries changes.
    /// </summary>
    private async Task ApplyOnceAsync(UnitOfWork unitOfWork, SeedFiles.SeedFile file, string part, Func<Task> apply, CancellationToken cancellationToken)
    {
        var checksum = SeedFiles.Checksum(file.Path);
        var applied = await unitOfWork.Session.Query<SeedHistory>().SingleOrDefaultAsync(h => h.FileName == file.FileName && h.Part == part, cancellationToken);
        if (applied is not null)
        {
            if (applied.Checksum != checksum && part is not ("sample" or "pack"))
            {
                logger.LogWarning("Seed file {File} ({Part}) changed after it was applied on {AppliedAt}; it is not applied again. Add a new stamped file for the change.", file.FileName, part, applied.AppliedAt);
            }

            return;
        }

        await apply();
        await unitOfWork.Session.SaveAsync(SeedHistory.Create(Guid.CreateVersion7(), file.FileName, part, checksum, "seed", DateTimeOffset.UtcNow), cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// ADR-098: when the products of a country pack changed since this stack applied it, publishes them as new versions, so a
    /// running demo gets the change without a reset. Only products nobody else touched: the version in force was written by the
    /// seed and there is no newer one.
    /// </summary>
    private async Task RefreshProductsAsync(IServiceProvider services, UnitOfWork unitOfWork, SeedFiles.SeedFile file, bool fresh, CancellationToken cancellationToken)
    {
        const string part = "products";
        var checksum = SeedFiles.Checksum(file.Path);
        var applied = await unitOfWork.Session.Query<SeedHistory>().SingleOrDefaultAsync(h => h.FileName == file.FileName && h.Part == part, cancellationToken);
        if (applied?.Checksum == checksum)
        {
            return;
        }

        if (!fresh)
        {
            using var document = JsonDocument.Parse(await File.ReadAllTextAsync(file.Path, cancellationToken));
            var root = document.RootElement;
            var seeded = new List<JsonElement> { root };
            if (root.TryGetProperty("pack", out var pack) && pack.TryGetProperty("products", out var more))
            {
                seeded.AddRange(more.EnumerateArray());
            }

            var products = services.GetRequiredService<SvcProducts>();
            foreach (var product in seeded)
            {
                var code = product.GetProperty("productCode").GetString()!;
                var latest = await unitOfWork.Session.Query<ProductVersion>().Where(p => p.ProductCode == code).OrderByDescending(p => p.VersionNumber).FirstOrDefaultAsync(cancellationToken);
                var definition = ProductDefinition.Parse(product.GetProperty("definition").GetRawText()).ToJson();
                if (latest is not { Status: ProductVersionStatus.Published, CreatedBy: "seed" } || ProductDefinition.Parse(latest.DesignJson ?? latest.DefinitionJson).ToJson() == definition)
                {
                    continue;
                }

                var draft = await products.CreateDraftAsync(code, latest.Name, definition, "seed", cancellationToken);
                await products.RequestPublicationAsync(draft.Id, "seed:submitter", "Changed in the demo setup", cancellationToken);
                await products.ApprovePublicationAsync(draft.Id, "seed:approver", cancellationToken);
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("Seed file {File} changed: version {Version} of {ProductCode} published", file.FileName, draft.VersionNumber, code);
                }
            }
        }

        if (applied is not null)
        {
            await unitOfWork.Session.DeleteAsync(applied, cancellationToken);
            await unitOfWork.Session.FlushAsync(cancellationToken);
        }

        await unitOfWork.Session.SaveAsync(SeedHistory.Create(Guid.CreateVersion7(), file.FileName, part, checksum, "seed", DateTimeOffset.UtcNow), cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);
    }

    /// <summary>ADR-098: the lookups of a file of their own; one the country has already is left as it is.</summary>
    private static async Task SeedLookupFileAsync(IServiceProvider services, UnitOfWork unitOfWork, string path, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path, cancellationToken));
        var entries = document.RootElement.GetProperty("lookups").Deserialize<List<LookupPackageEntry>>(ProductDefinition.JsonOptions)!;
        await services.GetRequiredService<SvcCountryLookups>().ImportAsync(new LookupImportInput(new LookupPackage(LookupPackage.CurrentFormat, string.Empty, DateTimeOffset.UtcNow, entries), Overwrite: false), "seed", cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);
    }

    /// <summary>ADR-069: each risk matrix of the file that the library does not have yet: draft, submit, second-person publish.</summary>
    private static async Task SeedRiskMatricesAsync(IServiceProvider services, UnitOfWork unitOfWork, string path, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path, cancellationToken));
        if (!document.RootElement.TryGetProperty("riskMatrices", out var seeded))
        {
            return;
        }

        var matrices = services.GetRequiredService<SvcRiskMatrices>();
        var existing = (await matrices.ListAsync(cancellationToken)).Versions.Select(m => m.Code).ToHashSet(StringComparer.Ordinal);
        foreach (var item in seeded.EnumerateArray())
        {
            var input = item.Deserialize<RiskMatrixInput>(ProductDefinition.JsonOptions)!;
            if (existing.Contains(input.Code))
            {
                continue;
            }

            var draft = await matrices.CreateDraftAsync(input, "seed", cancellationToken);
            await matrices.SubmitAsync(draft.Id, "Seeded by the demo setup (synthetic scores)", "seed:submitter", cancellationToken);
            await matrices.ApproveAsync(draft.Id, "seed:approver", cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
        }
    }

    /// <summary>
    /// ADR-072: the lookups the file's service carries go into the library (the library has no lookup of that code yet),
    /// so the Lookups page lists them and the service copies them back in when it is submitted.
    /// </summary>
    private static async Task SeedLookupsAsync(IServiceProvider services, UnitOfWork unitOfWork, string path, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path, cancellationToken));
        if (!document.RootElement.TryGetProperty("definition", out var definition) || !definition.TryGetProperty("lookups", out var seeded) || seeded.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var lookups = services.GetRequiredService<SvcCountryLookups>();
        var existing = (await lookups.ListAsync(cancellationToken)).Select(l => l.Code).ToHashSet(StringComparer.Ordinal);
        var options = seeded.Deserialize<Dictionary<string, List<LookupOption>>>(ProductDefinition.JsonOptions) ?? [];
        var entries = options.Where(o => !existing.Contains(o.Key))
            .Select(o => new LookupPackageEntry(o.Key, SeedLookupNames.GetValueOrDefault(o.Key) ?? new LocalText("en", o.Key), o.Value.Select((item, i) => new LookupPackageItem(item.Code, item.Label, i, DateTimeOffset.UnixEpoch, null)).ToList()))
            .ToList();
        if (entries.Count > 0)
        {
            await lookups.ImportAsync(new LookupImportInput(new LookupPackage(LookupPackage.CurrentFormat, string.Empty, DateTimeOffset.UtcNow, entries), Overwrite: false), "seed", cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
        }
    }

    private static readonly Dictionary<string, LocalText> SeedLookupNames = new(StringComparer.Ordinal)
    {
        ["purpose"] = LocalText.Of(("en", "Purpose of travel"), ("ar", "غرض السفر")),
    };

    /// <summary>Each reusable workflow block of the file that the country does not have yet: draft, submit, second-person publish.</summary>
    private static async Task SeedBlocksAsync(IServiceProvider services, UnitOfWork unitOfWork, string path, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path, cancellationToken));
        if (!document.RootElement.TryGetProperty("blocks", out var seeded))
        {
            return;
        }

        var blocks = services.GetRequiredService<SvcWorkflowBlocks>();
        var existing = (await blocks.ListAsync(cancellationToken)).Select(b => b.Code).ToHashSet(StringComparer.Ordinal);
        foreach (var item in seeded.EnumerateArray())
        {
            var input = item.Deserialize<WorkflowBlockInput>(ProductDefinition.JsonOptions)!;
            if (existing.Contains(input.Code))
            {
                continue;
            }

            var draft = await blocks.CreateDraftAsync(input, "seed", cancellationToken);
            await blocks.SubmitAsync(draft.Id, "Seeded by the demo setup", "seed:submitter", cancellationToken);
            await blocks.ApproveAsync(draft.Id, "seed:approver", cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
        }
    }

    /// <summary>The file's sample product and carrier policy, when the node has no product yet.</summary>
    private static async Task SeedSampleAsync(IServiceProvider services, UnitOfWork unitOfWork, string path, CancellationToken cancellationToken)
    {
        var products = services.GetRequiredService<SvcProducts>();
        if (await products.AnyAsync(cancellationToken))
        {
            return;
        }

        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path, cancellationToken));
        var root = document.RootElement;
        var draft = await products.CreateDraftAsync(root.GetProperty("productCode").GetString()!, root.GetProperty("name").GetString()!, root.GetProperty("definition").GetRawText(), "seed", cancellationToken);
        await products.RequestPublicationAsync(draft.Id, "seed:submitter", "Seeded by the demo setup", cancellationToken);
        await products.ApprovePublicationAsync(draft.Id, "seed:approver", cancellationToken);
        if (root.TryGetProperty("carrierPolicy", out var carrier))
        {
            var policy = carrier.Deserialize<CarrierPolicyInput>(Infra.Messaging.Outbox.JsonOptions)!;
            await services.GetRequiredService<SvcCarrierPolicy>().SaveAsync(policy, "seed", cancellationToken);
        }

        await unitOfWork.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// ADR-047: an approved grant for every other demo country and the credential it gave back, so the countries of a demo
    /// stack can exchange messages at once. Allowed from private and loopback addresses only. Existing ones are kept.
    /// </summary>
    private async Task SeedCountryGrantsAsync(IServiceProvider services, UnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        if (!File.Exists(options.CountryGrantsPath))
        {
            return;
        }

        var grants = JsonSerializer.Deserialize<SeedCountryGrants>(await File.ReadAllTextAsync(options.CountryGrantsPath, cancellationToken), Infra.Messaging.Outbox.JsonOptions)!;
        var clients = services.GetRequiredService<SvcIntegrationClients>();
        foreach (var given in grants.Given)
        {
            await clients.SeedCountryGrantAsync(given.ClientId, given.Country, given.ClientSecret, given.TotpKey, PrivateNetworks, cancellationToken);
        }

        var partners = services.GetRequiredService<SvcPartnerAccess>();
        var held = (await partners.ListAsync(cancellationToken)).Where(p => p.ClientId is not null).Select(p => p.Country).ToHashSet(StringComparer.Ordinal);
        foreach (var received in grants.Received.Where(r => !held.Contains(r.Country)))
        {
            await partners.SaveAsync(received.Country, new PartnerCredentialInput(received.ClientId, received.ClientSecret, received.TotpKey), "seed", cancellationToken);
        }

        await unitOfWork.CommitAsync(cancellationToken);
    }

    private static readonly string[] PrivateNetworks = ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "127.0.0.1", "::1"];

    /// <summary>Adds each pack product that does not exist yet (draft, request, second-person approval) and the templates once.</summary>
    private static async Task SeedPackAsync(IServiceProvider services, UnitOfWork unitOfWork, string sample, ILogger logger, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(sample, cancellationToken));
        if (!document.RootElement.TryGetProperty("pack", out var pack))
        {
            return;
        }

        var products = services.GetRequiredService<SvcProducts>();
        var existing = (await products.ListAsync(cancellationToken)).Select(p => p.ProductCode).ToHashSet(StringComparer.Ordinal);
        if (pack.TryGetProperty("products", out var packProducts))
        {
            foreach (var product in packProducts.EnumerateArray())
            {
                var code = product.GetProperty("productCode").GetString()!;
                if (existing.Contains(code))
                {
                    continue;
                }

                // A product whose workflow needs something this node lacks (for example the national-register connection) is skipped, not half-seeded.
                var definition = product.GetProperty("definition").GetRawText();
                var check = await products.ValidateAsync(definition, cancellationToken);
                if (check.Issues.Count > 0 || check.ProductProblems.Count > 0)
                {
                    logger.LogWarning("Country pack product {ProductCode} not seeded: {Problems}", code, string.Join("; ", check.Issues.Select(i => i.Message).Concat(check.ProductProblems)));
                    continue;
                }

                var draft = await products.CreateDraftAsync(code, product.GetProperty("name").GetString()!, definition, "seed", cancellationToken);
                await products.RequestPublicationAsync(draft.Id, "seed:submitter", "Seeded by the demo setup (country pack)", cancellationToken);
                await products.ApprovePublicationAsync(draft.Id, "seed:approver", cancellationToken);
                await unitOfWork.CommitAsync(cancellationToken);
            }
        }

        var templates = services.GetRequiredService<SvcNotificationTemplates>();
        if (pack.TryGetProperty("notifications", out var notices) && (await templates.CatalogueAsync(cancellationToken)).Current.Count == 0)
        {
            foreach (var notice in notices.EnumerateArray())
            {
                var input = notice.Deserialize<NotificationTemplateInput>(Infra.Messaging.Outbox.JsonOptions)!;
                await templates.SaveAsync(input with { Channel = string.IsNullOrEmpty(input.Channel) ? NotificationTemplateRules.Email : input.Channel }, "seed", cancellationToken);
            }

            await unitOfWork.CommitAsync(cancellationToken);
        }

        // ADR-049: the demo country's preferences for submissions to several countries and its risk rules, active at once.
        var settings = services.GetRequiredService<Infra.Services.Settings.SvcCountrySettings>();
        if (pack.TryGetProperty("settings", out var seeded) && (await settings.ListAsync(cancellationToken)).Count == 0)
        {
            var input = seeded.Deserialize<Infra.Services.Settings.CountrySettingsInput>(Infra.Services.Settings.SvcCountrySettings.Json)!;
            var draft = await settings.CreateDraftAsync(input, "seed", cancellationToken);
            await settings.SubmitAsync(draft.Id, "seed:submitter", cancellationToken);
            var active = await settings.ActivateAsync(draft.Id, "seed:approver", cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);
            await services.GetRequiredService<Infra.Services.Exchange.SvcCountryProfile>().PublishAsync(cancellationToken, active.Body);
            await unitOfWork.CommitAsync(cancellationToken);
        }
    }
}
