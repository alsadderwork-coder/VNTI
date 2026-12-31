namespace Vnti.Core.Domain.Entities;

/// <summary>The home's public copy of a country's profile (ADR-028): participation tier, nationality code, fast-track lanes. Written only by that country's node.</summary>
public class CountryProfileEntry
{
    /// <summary>The country code.</summary>
    public virtual string Id { get; protected set; } = string.Empty;
    public virtual int Version { get; protected set; }
    public virtual string Participation { get; set; } = string.Empty;
    /// <summary>ICAO alpha-3 code on this country's passports (for example JAM).</summary>
    public virtual string? NationalityCode { get; set; }
    public virtual string? FastTrackLanes { get; set; }

    /// <summary>Comma-separated member countries whose lane credentials this country admits to its lanes (ADR-033 R5).</summary>
    public virtual string LaneRecognition { get; set; } = string.Empty;
    public virtual DateTimeOffset PublishedAt { get; set; }

    /// <summary>ADR-049: may be the primary (first approving) country for citizens of non-members.</summary>
    public virtual bool AcceptsNonMemberNationals { get; set; }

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
    public virtual int ClearanceWindowHours { get; set; } = 168;

    /// <summary>ADR-063 (walkthrough item 12): as the hosting country, document types not sent to a destination, "CC:type" comma separated.</summary>
    public virtual string? WithheldDocuments { get; set; }

    /// <summary>The country's own portal colours, #rrggbb; null: its flag colours.</summary>
    public virtual string? PrimaryColour { get; set; }

    public virtual string? AccentColour { get; set; }

    public virtual string? SidebarColour { get; set; }

    /// <summary>ADR-081: the title the country gave its portal; null: VNTI.</summary>
    public virtual string? PortalTitle { get; set; }

    public virtual string? PortalTitleAr { get; set; }

    /// <summary>ADR-098: the country's list of cities for the address form, as JSON; null: it keeps none.</summary>
    public virtual string? CitiesJson { get; set; }

    protected CountryProfileEntry()
    {
    }

    public static CountryProfileEntry Create(string country, string participation, string? nationalityCode, string? fastTrackLanes, DateTimeOffset publishedAt) => new()
    {
        Id = country,
        Participation = participation,
        NationalityCode = nationalityCode,
        FastTrackLanes = fastTrackLanes,
        PublishedAt = publishedAt,
    };
}
