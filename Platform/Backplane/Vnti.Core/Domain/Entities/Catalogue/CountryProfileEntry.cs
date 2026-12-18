namespace Vnti.Core.Domain.Entities;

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

    /// <summary>ADR-049: may be the primary (first approving) country for citizens of non-members.</summary>
    public virtual bool AcceptsNonMemberNationals { get; set; }

    /// <summary>ADR-049: perCountry or single, when this country approves first.</summary>
    public virtual string? PaymentMode { get; set; }

    /// <summary>ADR-049: automatic or onRequest.</summary>
    public virtual string? CardIssue { get; set; }

    /// <summary>ADR-049: units of this country's currency for one unit of each other currency, as a JSON object.</summary>
    public virtual string? ExchangeRatesJson { get; set; }

    /// <summary>ADR-051 decision 3: days after a refusal before the country can be asked again.</summary>
    public virtual int ReapplyAfterDays { get; set; }

    /// <summary>ADR-051 decision 1: the country's traveller portal (scheme and host only).</summary>
    public virtual string? TravellerPortalUrl { get; set; }

    /// <summary>ADR-061 decision 6: takes applications from travellers not yet confirmed in person.</summary>
    public virtual bool AcceptsPartiallyVerified { get; set; } = true;

    /// <summary>ADR-061 decision 6: another member's in-person confirmation counts for this country.</summary>
    public virtual bool TrustsOtherConfirmations { get; set; } = true;

    /// <summary>ADR-063: the youngest age at which the country takes an application.</summary>
    public virtual int MinimumAge { get; set; } = 18;

    /// <summary>ADR-063: months the passport must still be valid when the application is made.</summary>
    public virtual int MinimumPassportValidityMonths { get; set; } = 6;

    /// <summary>ADR-063: only a passport whose chip VNTI verified is accepted.</summary>
    public virtual bool ChipPassportRequired { get; set; }

    /// <summary>ADR-063: how many hours before departure trip clearance opens.</summary>
    public virtual int ClearanceWindowHours { get; set; } = 24;

    /// <summary>ADR-063 (walkthrough item 12): as the hosting country, document types not sent to a destination, "CC:type" comma separated.</summary>
    public virtual string? WithheldDocuments { get; set; }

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
