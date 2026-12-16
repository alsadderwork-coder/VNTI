using Microsoft.Extensions.Configuration;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Enums;

namespace Vnti.Api.Common;

/// <summary>
/// Identity of one deployment (a country's traveller home service, or its National Node). Bound from the "Deployment" section.
/// A node is bound to exactly one country for its whole life; nothing in a request can change it.
/// </summary>
public sealed class DeploymentOptions
{
    public const string Section = "Deployment";

    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string? CountryCode { get; set; }
    public int AccessTokenMinutes { get; set; } = 10;

    /// <summary>"Home" (the country's traveller home service, home:CC) or "Node" (its National Node, node:CC). ADR-044.</summary>
    public string? Role { get; set; }

    /// <summary>The store this deployment owns, from <see cref="Role"/>.</summary>
    public StoreKind PrimaryStore() => Role?.Trim().ToLowerInvariant() switch
    {
        "home" => StoreKind.Home,
        "node" => StoreKind.Node,
        _ => throw new InvalidOperationException("Deployment:Role must be Home or Node."),
    };

    /// <summary>Reads the primary store from configuration before the host is built.</summary>
    public static StoreKind PrimaryStore(IConfiguration configuration) =>
        (configuration.GetSection(Section).Get<DeploymentOptions>() ?? new DeploymentOptions()).PrimaryStore();

    public CountryCode? ParseCountry(StoreKind store)
    {
        if (store != StoreKind.Node)
        {
            return null;
        }

        return Vnti.Core.Domain.Common.CountryCode.TryParse(CountryCode, out var code)
            ? code
            : throw new InvalidOperationException("Deployment:CountryCode must be an ISO 3166-1 alpha-2 code for a node.");
    }

    /// <summary>The federation identity of this deployment (ADR-031): node:CC for a National Node, home:CC for a country's traveller service.</summary>
    public string DeploymentId(StoreKind store)
    {
        if (!Vnti.Core.Domain.Common.CountryCode.TryParse(CountryCode, out var code))
        {
            throw new InvalidOperationException("Deployment:CountryCode must be an ISO 3166-1 alpha-2 code: every deployment belongs to one country.");
        }

        return store == StoreKind.Node ? Vnti.Core.Services.Messaging.Deployments.Node(code.Value) : Vnti.Core.Services.Messaging.Deployments.Home(code.Value);
    }
}
