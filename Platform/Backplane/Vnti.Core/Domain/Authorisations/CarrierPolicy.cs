namespace Vnti.Core.Domain.Authorisations;

/// <summary>
/// A destination's carrier check service level and the fallback carriers apply when its node does not
/// answer (FR-CRE-012). Versions are never edited; the newest is current and is published to the home
/// so that carriers can read it while the node is down.
/// </summary>
public class CarrierPolicy
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;
    public virtual int PolicyVersion { get; protected set; }
    public virtual decimal AvailabilityTargetPercent { get; protected set; }
    public virtual string Fallback { get; protected set; } = string.Empty;
    public virtual string Instructions { get; protected set; } = string.Empty;
    public virtual string Contact { get; protected set; } = string.Empty;
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }

    protected CarrierPolicy()
    {
    }

    public static CarrierPolicy Create(Guid id, string countryCode, int policyVersion, decimal availabilityTargetPercent, string fallback, string instructions, string contact, string createdBy, DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        PolicyVersion = policyVersion,
        AvailabilityTargetPercent = availabilityTargetPercent,
        Fallback = fallback,
        Instructions = instructions,
        Contact = contact,
        CreatedBy = createdBy,
        CreatedAt = now,
    };
}
