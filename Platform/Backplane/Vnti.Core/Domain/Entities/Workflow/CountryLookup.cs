namespace Vnti.Core.Domain.Entities;

/// <summary>
/// ADR-072 (after AMAN's System &gt; Lookups): a list of options in this country's lookup library, such as
/// "purpose". Forms and service questions name it by code; a service version copies the active items in when it is
/// submitted, so changing the library never changes a submitted or published version. A lookup has no active window
/// of its own: its items are retired one by one.
/// </summary>
public class CountryLookup
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;

    /// <summary>The code forms and questions name: 1 to 40 lower-case letters, digits or '-'.</summary>
    public virtual string Code { get; set; } = string.Empty;

    /// <summary>LocalText JSON: the name per language.</summary>
    public virtual string NameJson { get; set; } = "{}";
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual string UpdatedBy { get; set; } = string.Empty;
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected CountryLookup()
    {
    }

    public static CountryLookup Create(Guid id, string countryCode, string code, string nameJson, string actor, DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        Code = code,
        NameJson = nameJson,
        CreatedBy = actor,
        CreatedAt = now,
        UpdatedBy = actor,
        UpdatedAt = now,
    };
}

/// <summary>
/// ADR-072: one option of a <see cref="CountryLookup"/>. Items are never deleted: <see cref="ActiveTo"/> retires one,
/// and versions that already copied it keep showing it. <see cref="SortIndex"/> orders the list (lowest first, then code).
/// </summary>
public class CountryLookupItem
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid LookupId { get; protected set; }

    /// <summary>The answer stored when the item is chosen: 1 to 40 letters, digits, '-' or '_', unique within its lookup.</summary>
    public virtual string Code { get; set; } = string.Empty;

    /// <summary>LocalText JSON: the label per language.</summary>
    public virtual string LabelJson { get; set; } = "{}";
    public virtual int SortIndex { get; set; }
    public virtual DateTimeOffset ActiveFrom { get; set; }

    /// <summary>Exclusive end; null means open-ended.</summary>
    public virtual DateTimeOffset? ActiveTo { get; set; }
    public virtual string UpdatedBy { get; set; } = string.Empty;
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected CountryLookupItem()
    {
    }

    public static CountryLookupItem Create(Guid id, Guid lookupId, string code, string labelJson, int sortIndex, DateTimeOffset activeFrom, DateTimeOffset? activeTo, string actor, DateTimeOffset now) => new()
    {
        Id = id,
        LookupId = lookupId,
        Code = code,
        LabelJson = labelJson,
        SortIndex = sortIndex,
        ActiveFrom = activeFrom,
        ActiveTo = activeTo,
        UpdatedBy = actor,
        UpdatedAt = now,
    };
}
