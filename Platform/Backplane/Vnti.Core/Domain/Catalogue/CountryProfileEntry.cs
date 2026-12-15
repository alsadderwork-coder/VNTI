namespace Vnti.Core.Domain.Catalogue;

/// <summary>The home's public copy of a country's profile (ADR-028): participation tier, home attestation offer, fast-track lanes. Written only by that country's node.</summary>
public class CountryProfileEntry
{
    /// <summary>The country code.</summary>
    public virtual string Id { get; protected set; } = string.Empty;
    public virtual int Version { get; protected set; }
    public virtual string Participation { get; set; } = string.Empty;
    public virtual bool HomeAttestation { get; set; }

    /// <summary>ICAO alpha-3 code on this country's passports (for example JAM); null when it offers no home attestation.</summary>
    public virtual string? NationalityCode { get; set; }
    public virtual string? FastTrackLanes { get; set; }

    /// <summary>Comma-separated member countries whose lane credentials this country admits to its lanes (ADR-033 R5).</summary>
    public virtual string LaneRecognition { get; set; } = string.Empty;
    public virtual DateTimeOffset PublishedAt { get; set; }

    protected CountryProfileEntry()
    {
    }

    public static CountryProfileEntry Create(string country, string participation, bool homeAttestation, string? nationalityCode, string? fastTrackLanes, DateTimeOffset publishedAt) => new()
    {
        Id = country,
        Participation = participation,
        HomeAttestation = homeAttestation,
        NationalityCode = nationalityCode,
        FastTrackLanes = fastTrackLanes,
        PublishedAt = publishedAt,
    };
}
