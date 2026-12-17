namespace Vnti.Core.Domain.Entities;

/// <summary>
/// An address the home service pulls CSCA material from (ADR-057): a CSCA Master List, an LDIF download, or PEM or DER
/// certificates and CRLs, published by the ICAO PKD, a government or a partner. What it brings in waits for a second
/// administrator in the trust store, like a certificate imported by hand.
/// </summary>
public class PkdSource
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string Name { get; set; } = string.Empty;
    public virtual string Url { get; set; } = string.Empty;

    /// <summary>Alpha-3 codes to keep, as a JSON array; empty keeps every country in the file.</summary>
    public virtual string CountriesJson { get; set; } = "[]";
    public virtual bool Enabled { get; set; }

    /// <summary>Hours between automatic pulls; 0 pulls only when someone presses Pull now.</summary>
    public virtual int PullEveryHours { get; set; }
    public virtual DateTimeOffset? LastPulledAt { get; set; }
    public virtual bool? LastSucceeded { get; set; }
    public virtual string? LastResult { get; set; }
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }

    protected PkdSource()
    {
    }

    public static PkdSource Create(Guid id, string createdBy, DateTimeOffset now) => new() { Id = id, CreatedBy = createdBy, CreatedAt = now };
}

/// <summary>One pull or upload of PKD material and what it did, for the trust store's history (ADR-057).</summary>
public class PkdImportRun
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid? SourceId { get; protected set; }

    /// <summary>"pull", "scheduled" or "upload".</summary>
    public virtual string Origin { get; protected set; } = string.Empty;

    /// <summary>The source's name or the uploaded file's name.</summary>
    public virtual string Label { get; protected set; } = string.Empty;
    public virtual string Actor { get; protected set; } = string.Empty;
    public virtual DateTimeOffset RanAt { get; protected set; }
    public virtual bool Succeeded { get; set; }
    public virtual int Certificates { get; set; }
    public virtual int Staged { get; set; }
    public virtual int Duplicates { get; set; }
    public virtual int Skipped { get; set; }
    public virtual int CrlsApplied { get; set; }
    public virtual int CrlsIgnored { get; set; }

    /// <summary>Who signed a master list in the file, and whether the signature verified.</summary>
    public virtual string? Signers { get; set; }
    public virtual string? Problem { get; set; }

    protected PkdImportRun()
    {
    }

    public static PkdImportRun Create(Guid id, Guid? sourceId, string origin, string label, string actor, DateTimeOffset now) =>
        new() { Id = id, SourceId = sourceId, Origin = origin, Label = label, Actor = actor, RanAt = now };
}
