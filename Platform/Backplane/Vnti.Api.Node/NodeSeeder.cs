using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using NHibernate.Linq;
using Vnti.Core.Domain.Identity;
using Vnti.Core.Services.Security;
using Vnti.Infra.Persistence;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Node;

namespace Vnti.Api.Node;

public sealed class SeedOptions
{
    public List<SeedAccount> Accounts { get; set; } = [];
    public bool SampleProducts { get; set; }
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
public sealed class NodeSeeder(IServiceScopeFactory scopes, SeedOptions options, NodeSettings node, IWebHostEnvironment environment) : IHostedService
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

        var verification = services.GetRequiredService<SvcVerification>();
        var existing = (await verification.ListAsync(cancellationToken)).Select(v => v.ClientId).ToHashSet();
        foreach (var verifier in options.Verifiers.Where(v => !existing.Contains(v.ClientId) && File.Exists(v.PublicJwkPath)))
        {
            await verification.RegisterAsync(verifier.ClientId, verifier.Name, verifier.ClaimSet, await File.ReadAllTextAsync(verifier.PublicJwkPath, cancellationToken), "seed", cancellationToken);
        }

        await unitOfWork.CommitAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
