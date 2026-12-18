using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// One candidate record from one screening source, kept with its provenance (FR-SEC-002, 004):
/// source, source kind, list version, match attributes, confidence, time and the officer's resolution.
/// Never shown to the traveller (FR-SEC-007).
/// </summary>
public class ScreeningHit
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual Guid CheckId { get; protected set; }
    public virtual string Source { get; protected set; } = string.Empty;
    public virtual string SourceKind { get; protected set; } = string.Empty;
    public virtual string ListVersion { get; protected set; } = string.Empty;
    public virtual string MatchType { get; protected set; } = string.Empty;
    public virtual decimal Confidence { get; protected set; }
    public virtual string MatchAttributes { get; protected set; } = string.Empty;
    public virtual string Signature { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ObservedAt { get; protected set; }
    public virtual ScreeningHitStatus Status { get; set; }
    public virtual string? ResolvedBy { get; set; }
    public virtual string? Resolution { get; set; }
    public virtual DateTimeOffset? ResolvedAt { get; set; }

    /// <summary>ADR-063 (walkthrough item 11): the name that matched: "passport", or a variant as "purpose:script" (for example "native:Arab").</summary>
    public virtual string? MatchedName { get; set; }

    protected ScreeningHit()
    {
    }

    public static ScreeningHit Create(Guid id, Guid applicationId, Guid checkId, string source, string sourceKind, string listVersion, string matchType, decimal confidence, string matchAttributes, string signature, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        CheckId = checkId,
        Source = source,
        SourceKind = sourceKind,
        ListVersion = listVersion,
        MatchType = matchType,
        Confidence = confidence,
        MatchAttributes = matchAttributes,
        Signature = signature,
        ObservedAt = now,
        Status = ScreeningHitStatus.Unresolved,
    };
}
