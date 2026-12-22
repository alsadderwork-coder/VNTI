using System.Security.Cryptography;

namespace Vnti.Infra.Services.Operator;

/// <summary>ADR-073: the operator deployment's settings (section "Operator").</summary>
public sealed class OperatorSettings
{
    public const string Section = "Operator";

    /// <summary>The operator's name as travellers see it on the checkout ("collected by ...").</summary>
    public string Name { get; set; } = "VNTI";

    /// <summary>This service's own address as the payment provider and nodes reach it (provider webhooks come here).</summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:5600";

    /// <summary>The operator's payment provider (the simulator's SimPay in the demo) and its merchant account.</summary>
    public string ProviderBaseUrl { get; set; } = "http://localhost:5300";
    public string Merchant { get; set; } = "operator";

    /// <summary>The provider's webhook signing secret for the operator's merchant account.</summary>
    public string ProviderWebhookSecret { get; set; } = string.Empty;

    /// <summary>PEM file of the P-256 key that signs the published shared content.</summary>
    public string? ContentKeyPath { get; set; }

    /// <summary>Countries whose fees the operator may collect: secret shared with the node, display name.</summary>
    public Dictionary<string, OperatorCountry> Countries { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public OperatorCountry? Country(string? code) =>
        code is not null && Countries.TryGetValue(code.Trim().ToUpperInvariant(), out var country) && !string.IsNullOrEmpty(country.Secret) ? country : null;
}

public sealed class OperatorCountry
{
    public string Secret { get; set; } = string.Empty;
    public string? Name { get; set; }
}

/// <summary>The content signing key, loaded once.</summary>
public sealed class OperatorContentKey(ECDsa key)
{
    public ECDsa Key { get; } = key;

    public string PublicPem() => Key.ExportSubjectPublicKeyInfoPem();
}
