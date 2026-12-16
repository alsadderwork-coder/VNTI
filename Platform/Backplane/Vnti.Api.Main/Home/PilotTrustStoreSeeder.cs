using Vnti.Core.Services;
using Vnti.Infra.Integration;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Cards;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Settings;

namespace Vnti.Api.Main.Home;

/// <summary>
/// Pilot only: imports the simulator's synthetic CSCA certificates and CRLs into the trust store,
/// as a participating government would supply them (FR-ID-016). The two seed actors stand in for
/// the two administrators of dual control. Idempotent; refuses to run in Production; startup waits
/// for it (bounded retries) so the first identity verification already has trust material.
/// </summary>
public sealed partial class PilotTrustStoreSeeder(IServiceScopeFactory scopes, IHttpClientFactory httpClients, IConfiguration configuration, IWebHostEnvironment environment, ILogger<PilotTrustStoreSeeder> logger) : IHostedService
{
    private sealed record Material(string IssuingCountry, string Certificate, string Crl);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (environment.IsProduction())
        {
            throw new InvalidOperationException("Seeding is not allowed in Production.");
        }

        var http = httpClients.CreateClient(nameof(PilotTrustStoreSeeder));
        http.BaseAddress = new Uri(configuration["Providers:SimulatorBaseUrl"] ?? "http://localhost:5300/");
        IReadOnlyList<Material>? material = null;
        for (var attempt = 1; attempt <= 30 && material is null; attempt++)
        {
            try
            {
                material = await http.GetFromJsonAsync<List<Material>>("chip/v1/trust-material", cancellationToken);
            }
            catch (HttpRequestException)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }

        if (material is null)
        {
            LogSkipped(logger);
            return;
        }

        using var scope = scopes.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<UnitOfWork>();
        var trustStore = scope.ServiceProvider.GetRequiredService<SvcTrustStore>();
        var imported = 0;
        foreach (var item in material)
        {
            try
            {
                var anchor = await trustStore.ImportAsync(item.IssuingCountry, item.Certificate, "VNTI pilot simulator (synthetic, not a real CSCA)", "pilot-seed", cancellationToken);
                await trustStore.ApproveAsync(anchor.Id, "pilot-seed-approver", cancellationToken);
                await trustStore.ImportCrlAsync(anchor.Id, item.Crl, "pilot-seed", cancellationToken);
                imported++;
            }
            catch (ServiceProblemException exception) when (exception.Kind == ProblemKind.Conflict)
            {
                // Already held from an earlier start.
            }
        }

        await unitOfWork.CommitAsync(cancellationToken);
        LogSeeded(logger, imported);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pilot trust store seeding skipped: simulator trust material unavailable; chips will be unverifiable")]
    private static partial void LogSkipped(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Pilot trust store seeded with {Count} synthetic CSCA certificates")]
    private static partial void LogSeeded(ILogger logger, int count);
}
