using Vnti.Core.Domain.Enums;

namespace Vnti.Core.Domain.Entities;

/// <summary>
/// The traveller service's copy of what this country's node granted another member (ADR-047). Written only from the
/// node's signed message. Holds no secret and no TOTP key: those stay in the node.
/// </summary>
public class CountryGrant
{
    /// <summary>The member country the grant is for.</summary>
    public virtual string Id { get; protected set; } = string.Empty;
    public virtual int Version { get; protected set; }
    public virtual string ClientId { get; set; } = string.Empty;
    public virtual IntegrationClientStatus Status { get; set; }
    public virtual string PermissionsJson { get; set; } = "[]";
    public virtual string NetworksJson { get; set; } = "[]";
    public virtual int Revision { get; set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected CountryGrant()
    {
    }

    public static CountryGrant Create(string memberCountry) => new() { Id = memberCountry };
}
