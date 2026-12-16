namespace Vnti.Infra.Settings;

/// <summary>
/// ADR-045: search sync to the country's OpenSearch index, behind its own switch (as AMAN's ElasticSearch:IsEnabled).
/// Off on the demo; when off no change is recorded and nothing is sent.
/// </summary>
public sealed class OpenSearchSettings
{
    public const string Section = "OpenSearch";

    public bool IsEnabled { get; init; }

    public string Url { get; init; } = "http://localhost:9200";

    /// <summary>Index names are {IndexPrefix}-{country}-{entity}, e.g. vnti-jm-cases.</summary>
    public string IndexPrefix { get; init; } = "vnti";

    public string? Username { get; init; }

    public string? Password { get; init; }

    /// <summary>Replicas per index; 0 on a single-node cluster.</summary>
    public int NumberOfReplicas { get; init; }
}
