using System.Security.Cryptography.X509Certificates;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Infra.Security.Chip;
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
/// Pilot only: imports the simulator's CSCA certificates and CRLs into the trust store, as a participating government
/// would supply them (FR-ID-016): the synthetic ones and, ADR-050, those uploaded to the simulated civil register's PKD
/// page. The two seed actors stand in for the two administrators of dual control. Idempotent; refuses to run in
/// Production; startup waits for the first import (bounded retries) so the first identity verification already has
/// trust material, then it looks again every Seed:TrustMaterialRefreshSeconds (default 60, 0 = never) for new
/// certificates and newer CRLs.
/// </summary>
public sealed partial class PilotTrustStoreSeeder(IServiceScopeFactory scopes, IHttpClientFactory httpClients, IConfiguration configuration, IWebHostEnvironment environment, ILogger<PilotTrustStoreSeeder> logger) : IHostedService, IDisposable
{
    private sealed record Material(string IssuingCountry, string Certificate, string? Crl);

    private CancellationTokenSource? _stopping = new();
    private Task? _refresh;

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
        }
        else
        {
            var imported = await ImportAsync(material, cancellationToken);
            LogSeeded(logger, imported);
        }

        var seconds = configuration.GetValue("Seed:TrustMaterialRefreshSeconds", 60);
        if (seconds > 0)
        {
            _refresh = RefreshAsync(http, TimeSpan.FromSeconds(seconds), _stopping?.Token ?? new CancellationToken(canceled: true));
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // The host may dispose its services before or instead of stopping them (test hosts do), or meanwhile: whoever
        // takes the source is the only one to use it.
        using var stopping = Interlocked.Exchange(ref _stopping, null);
        if (stopping is null)
        {
            return;
        }

        await stopping.CancelAsync();
        if (_refresh is not null)
        {
            await _refresh.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    public void Dispose()
    {
        using var stopping = Interlocked.Exchange(ref _stopping, null);
        stopping?.Cancel();
    }

    private async Task RefreshAsync(HttpClient http, TimeSpan every, CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(every);
        try
        {
            while (await timer.WaitForNextTickAsync(stopping))
            {
                try
                {
                    var material = await http.GetFromJsonAsync<List<Material>>("chip/v1/trust-material", stopping);
                    var imported = material is null ? 0 : await ImportAsync(material, stopping);
                    if (imported > 0)
                    {
                        LogSeeded(logger, imported);
                    }
                }
                catch (Exception e) when (!stopping.IsCancellationRequested)
                {
                    LogRefreshFailed(logger, e.Message);
                }
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
        }
    }

    /// <summary>Imports and approves new CSCA certificates, and takes a CRL that is newer than the one held.</summary>
    private async Task<int> ImportAsync(IReadOnlyList<Material> material, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<UnitOfWork>();
        var trustStore = scope.ServiceProvider.GetRequiredService<SvcTrustStore>();
        var held = (await trustStore.ListAsync(cancellationToken)).ToDictionary(a => a.Thumbprint, StringComparer.Ordinal);
        var changed = 0;
        foreach (var item in material)
        {
            try
            {
                using var certificate = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(item.Certificate));
                var thumbprint = PassiveAuthenticator.Thumbprint(certificate);
                Guid id;
                DateTimeOffset? crlHeld = null;
                if (held.TryGetValue(thumbprint, out var existing))
                {
                    if (existing.Status != TrustAnchorStatus.Active)
                    {
                        // Withdrawn or awaiting approval by an administrator: left as the administrators set it.
                        continue;
                    }

                    id = existing.Id;
                    crlHeld = existing.CrlThisUpdate;
                }
                else
                {
                    var anchor = await trustStore.ImportAsync(item.IssuingCountry, item.Certificate, "VNTI pilot simulator (synthetic CSCA, or one uploaded to its PKD page; not a production trust source)", "pilot-seed", cancellationToken);
                    await trustStore.ApproveAsync(anchor.Id, "pilot-seed-approver", cancellationToken);
                    id = anchor.Id;
                    changed++;
                }

                if (item.Crl is not null && (crlHeld is null || CrlReader.ReadAndVerify(Convert.FromBase64String(item.Crl), certificate).ThisUpdate > crlHeld))
                {
                    await trustStore.ImportCrlAsync(id, item.Crl, "pilot-seed", cancellationToken);
                    changed += held.ContainsKey(thumbprint) ? 1 : 0;
                }
            }
            catch (ServiceProblemException exception) when (exception.Kind is ProblemKind.Conflict or ProblemKind.Invalid)
            {
                // Already held, or refused by the trust store's own checks (not a CA, CRL of another CA): skipped.
                LogRefused(logger, item.IssuingCountry, exception.Message);
            }
            catch (System.Security.Cryptography.CryptographicException exception)
            {
                LogRefused(logger, item.IssuingCountry, exception.Message);
            }
        }

        await unitOfWork.CommitAsync(cancellationToken);
        return changed;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pilot trust store seeding skipped: simulator trust material unavailable; chips will be unverifiable")]
    private static partial void LogSkipped(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Pilot trust store: {Count} CSCA certificate(s) or CRL(s) taken from the simulators")]
    private static partial void LogSeeded(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pilot trust store: trust material for {Country} refused: {Reason}")]
    private static partial void LogRefused(ILogger logger, string country, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pilot trust store refresh failed: {Reason}")]
    private static partial void LogRefreshFailed(ILogger logger, string reason);
}
