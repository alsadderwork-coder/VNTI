using Vnti.Core.Domain.Shared;

namespace Vnti.Infra.Services.Node;

/// <summary>Settings of one National Node that its services need. Bound from configuration by the host.</summary>
public sealed record NodeSettings(
    CountryCode Country,
    Uri PublicBaseUrl,
    Uri PaymentReturnUrl,
    string PaymentWebhookSecret)
{
    public string DeploymentId => $"node:{Country.Value}";

    public string CountryValue => Country.Value;
}
