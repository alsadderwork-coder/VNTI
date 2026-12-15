namespace Vnti.Core.Domain.Travellers;

/// <summary>What a continuity case carries over to the new travel document (FR-ID-011).</summary>
public enum ContinuityChange
{
    /// <summary>A new passport with the same name and nationality.</summary>
    Renewal,
    Name,
    Nationality,
    NameAndNationality,
}

public enum ContinuityStatus
{
    /// <summary>A name or nationality change was requested; the new passport has not been verified yet.</summary>
    AwaitingVerification,

    /// <summary>Resolved automatically: every continuity check passed.</summary>
    Resolved,

    /// <summary>Ambiguous: a platform reviewer decides. The profile is on hold meanwhile.</summary>
    Review,
    Approved,
    Rejected,
    Withdrawn,
}

/// <summary>
/// Identity continuity across a passport renewal or a change of name or nationality (FR-ID-011). The first
/// verification of a new travel document on an active profile compares the live face with the profile's own
/// gallery enrolment, searches the gallery for other profiles, and checks the chip. A clean renewal, or a single
/// change backed by a verified chip, resolves automatically; anything else goes to human review. Date of birth
/// never changes here: that is a data correction (FR-ID-013).
/// </summary>
public class IdentityContinuityCase
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual Guid DocumentId { get; protected set; }
    public virtual ContinuityChange Change { get; protected set; }
    public virtual ContinuityStatus Status { get; set; }

    /// <summary>The traveller's reason for a change (empty for a renewal).</summary>
    public virtual string Reason { get; protected set; } = string.Empty;

    /// <summary>Encrypted proposed names and nationality, for a change.</summary>
    public virtual string? ProposedProtected { get; protected set; }

    /// <summary>Encrypted details before the change was applied.</summary>
    public virtual string? BeforeProtected { get; set; }

    /// <summary>The checks and their results, readable by a reviewer; no biometric data.</summary>
    public virtual string? Findings { get; set; }

    public virtual string? ResolvedBy { get; set; }
    public virtual string? DecisionNote { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset? ResolvedAt { get; set; }

    protected IdentityContinuityCase()
    {
    }

    public static IdentityContinuityCase Create(Guid id, Guid travellerId, Guid documentId, ContinuityChange change, ContinuityStatus status, string reason, string? proposedProtected, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        DocumentId = documentId,
        Change = change,
        Status = status,
        Reason = reason,
        ProposedProtected = proposedProtected,
        CreatedAt = now,
    };
}
