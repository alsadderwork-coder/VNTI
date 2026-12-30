namespace Vnti.Core.Domain.Entities;

/// <summary>
/// A message a workflow Notification step leaves for one officer of this country (Ahmad 21 Dec 2026, ADR-071): the
/// officer who has claimed the case, or each active account holding the step's role. Read in the government portal.
/// </summary>
public class StaffNotification
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string Recipient { get; protected set; } = string.Empty;
    public virtual Guid? ApplicationId { get; protected set; }
    public virtual string? ApplicationNumber { get; protected set; }
    public virtual string Message { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset? ReadAt { get; set; }

    /// <summary>ADR-094: which message of the platform this is, so the portal shows it in the reader's language; null for a workflow's own text.</summary>
    public virtual string? Code { get; set; }

    protected StaffNotification()
    {
    }

    public static StaffNotification Create(Guid id, string recipient, Guid? applicationId, string? applicationNumber, string message, DateTimeOffset now) => new()
    {
        Id = id,
        Recipient = recipient,
        ApplicationId = applicationId,
        ApplicationNumber = applicationNumber,
        Message = message,
        CreatedAt = now,
    };
}
