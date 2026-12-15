namespace Vnti.Core.Domain.Integrations;

public enum AdapterSettingStatus
{
    Proposed,
    Applied,
    Rejected,
    Superseded,
}

/// <summary>
/// A change to how this country uses one adapter (FR-ADM-001): switch it on or off, and its timeout.
/// Proposed by one administrator and applied only when a different one approves (dual control,
/// FR-AUD-010). Endpoints and credentials are never edited here; they stay in deployment configuration
/// and the secret manager (FR-PAY-010). The applied row is the one in force; earlier ones are kept.
/// </summary>
public class AdapterSettingChange
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string AdapterId { get; protected set; } = string.Empty;
    public virtual bool Enabled { get; protected set; }
    public virtual int TimeoutSeconds { get; protected set; }
    public virtual string Reason { get; protected set; } = string.Empty;
    public virtual string ProposedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ProposedAt { get; protected set; }
    public virtual AdapterSettingStatus Status { get; set; }
    public virtual string? DecidedBy { get; set; }
    public virtual DateTimeOffset? DecidedAt { get; set; }
    public virtual string? DecisionNote { get; set; }

    protected AdapterSettingChange()
    {
    }

    public static AdapterSettingChange Propose(Guid id, string adapterId, bool enabled, int timeoutSeconds, string reason, string proposedBy, DateTimeOffset now) => new()
    {
        Id = id,
        AdapterId = adapterId,
        Enabled = enabled,
        TimeoutSeconds = timeoutSeconds,
        Reason = reason,
        ProposedBy = proposedBy,
        ProposedAt = now,
        Status = AdapterSettingStatus.Proposed,
    };
}
