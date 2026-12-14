using Vnti.Domain.Shared;

namespace Vnti.Infrastructure.Web;

/// <summary>
/// Identity of one deployment (the hub, or one National Node). Bound from the "Deployment" section.
/// A node is bound to exactly one country for its whole life; nothing in a request can change it.
/// </summary>
public sealed class DeploymentOptions
{
    public const string Section = "Deployment";

    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string? CountryCode { get; set; }
    public int AccessTokenMinutes { get; set; } = 10;

    public CountryCode? ParseCountry(StoreKind store)
    {
        if (store != StoreKind.Node)
        {
            return null;
        }

        return Domain.Shared.CountryCode.TryParse(CountryCode, out var code)
            ? code
            : throw new InvalidOperationException("Deployment:CountryCode must be an ISO 3166-1 alpha-2 code for a node.");
    }
}
