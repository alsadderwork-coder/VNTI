using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Notifications;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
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
}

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

        var products = services.GetRequiredService<SvcProducts>();
        var sample = Path.Combine(AppContext.BaseDirectory, "SeedData", $"{node.CountryValue}.json");
        if (options.SampleProducts && File.Exists(sample) && !await products.AnyAsync(cancellationToken))
        {
            using var document = JsonDocument.Parse(await File.ReadAllTextAsync(sample, cancellationToken));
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

        if (options.CountryPack && File.Exists(sample))
        {
            await SeedPackAsync(services, unitOfWork, sample, logger, cancellationToken);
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
    }
}
