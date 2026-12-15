namespace Vnti.Core.Domain.Notifications;

/// <summary>
/// One version of a destination's traveller notification text for an event, language and channel
/// (FR-NOT-002). Versions are never edited: a change is a new version, and the newest one is used.
/// </summary>
public class NotificationTemplate
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;
    public virtual string EventKey { get; protected set; } = string.Empty;
    public virtual string Language { get; protected set; } = string.Empty;
    public virtual string Channel { get; protected set; } = string.Empty;
    public virtual int TemplateVersion { get; protected set; }
    public virtual string Subject { get; protected set; } = string.Empty;
    public virtual string Body { get; protected set; } = string.Empty;
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }

    protected NotificationTemplate()
    {
    }

    public static NotificationTemplate Create(Guid id, string countryCode, string eventKey, string language, string channel, int templateVersion, string subject, string body, string createdBy, DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        EventKey = eventKey,
        Language = language,
        Channel = channel,
        TemplateVersion = templateVersion,
        Subject = subject,
        Body = body,
        CreatedBy = createdBy,
        CreatedAt = now,
    };
}
