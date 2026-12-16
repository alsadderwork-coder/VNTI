using System.Collections.Concurrent;

namespace Vnti.Simulation.Api;

public sealed class SimulatorOptions
{
    public string PublicBaseUrl { get; set; } = "http://localhost:5300";

    /// <summary>Each member's traveller home service (ADR-031): demo travellers register there; any of them lists the public carrier fallbacks.</summary>
    public Dictionary<string, string> Homes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> WebhookSecrets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Nodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Each node's Vnti.Api.Integration address (ADR-044), where a provider's signed callbacks and feeds go and where
    /// verifiers take tokens. A country without an entry uses its <see cref="Nodes"/> address.
    /// </summary>
    public Dictionary<string, string> Integrations { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The integration address of a node's country, if the node is known.</summary>
    public bool TryGetIntegration(string country, out string baseUrl)
    {
        if (Integrations.TryGetValue(country, out var url) && !string.IsNullOrWhiteSpace(url))
        {
            baseUrl = url;
            return true;
        }

        return Nodes.TryGetValue(country, out baseUrl!);
    }
    public List<VerifierClient> Verifiers { get; set; } = [];
}

public sealed class VerifierClient
{
    public string ClientId { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public string ClaimSet { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string KeyPath { get; set; } = string.Empty;
}

public sealed record CheckoutRecord(string CheckoutId, Guid OrderId, decimal Amount, string Currency, string Description, string ReturnUrl, string WebhookUrl, string Merchant)
{
    public string Status { get; set; } = "open";

    public decimal Refunded { get; set; }

    public bool ChargedBack { get; set; }

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed record MailMessage(DateTimeOffset SentAt, string To, string Subject, string Body);

/// <summary>In-memory state of the simulators. Restarting the simulator clears it; that is intended.</summary>
public sealed class SimulatorState
{
    public ConcurrentDictionary<string, CheckoutRecord> Checkouts { get; } = new(StringComparer.Ordinal);
    public ConcurrentQueue<MailMessage> Mailbox { get; } = new();

    /// <summary>Refund id by idempotency key, so a retried request refunds once.</summary>
    public ConcurrentDictionary<string, string> Refunds { get; } = new(StringComparer.Ordinal);
    public ConcurrentDictionary<string, bool> Outages { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Surnames added to the synthetic national watchlist at run time, to exercise re-screening.</summary>
    public ConcurrentDictionary<string, DateTimeOffset> WatchlistAdditions { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The simulated national border system's view: latest revision per authorisation number.</summary>
    public ConcurrentDictionary<string, BorderRecord> BorderAuthorisations { get; } = new(StringComparer.Ordinal);

    /// <summary>Simulated national ETA or eVisa systems, keyed by "country/authorisation number" (ADR-033 R2).</summary>
    public ConcurrentDictionary<string, NationalRecord> NationalAuthorisations { get; } = new(StringComparer.Ordinal);

    public bool IsDown(string service) => Outages.TryGetValue(service, out var down) && down;
}
