namespace Vnti.Core.Domain.Catalogue;

/// <summary>The home's public copy of each destination's current carrier policy (FR-CRE-012). Written only by that destination's node.</summary>
public class CarrierPolicyEntry
{
    /// <summary>The destination's country code.</summary>
    public virtual string Id { get; protected set; } = string.Empty;
    public virtual int Version { get; protected set; }
    public virtual int PolicyVersion { get; set; }
    public virtual string PolicyJson { get; set; } = string.Empty;
    public virtual DateTimeOffset PublishedAt { get; set; }

    protected CarrierPolicyEntry()
    {
    }

    public static CarrierPolicyEntry Create(string destination, int policyVersion, string policyJson, DateTimeOffset publishedAt) => new()
    {
        Id = destination,
        PolicyVersion = policyVersion,
        PolicyJson = policyJson,
        PublishedAt = publishedAt,
    };
}
