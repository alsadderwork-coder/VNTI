using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// OP item 26: one outbound connection an HTTP step may call, managed in the government portal. A change (add,
/// edit or remove) is proposed by one administrator and takes effect only when a different one approves it
/// (dual control). The applied row of a name is the one in force; earlier rows are kept as history. The secret is
/// stored encrypted with the deployment's field key and is never returned to the portal.
/// </summary>
public class WorkflowConnectionChange
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string Name { get; protected set; } = string.Empty;
    public virtual bool Removal { get; protected set; }
    public virtual string BaseUrl { get; protected set; } = string.Empty;
    public virtual string AllowedHost { get; protected set; } = string.Empty;
    public virtual string? Description { get; protected set; }
    public virtual string? AuthHeader { get; protected set; }
    public virtual string? AuthScheme { get; protected set; }
    public virtual string? SecretProtected { get; protected set; }
    public virtual int TimeoutSeconds { get; protected set; }

    /// <summary>Ahmad 21 Dec 2026: the connection may receive personal data (an internal system such as a national register or the NCB).</summary>
    public virtual bool PersonalData { get; protected set; }
    public virtual string Reason { get; protected set; } = string.Empty;
    public virtual string ProposedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ProposedAt { get; protected set; }
    public virtual AdapterSettingStatus Status { get; set; }
    public virtual string? DecidedBy { get; set; }
    public virtual DateTimeOffset? DecidedAt { get; set; }
    public virtual string? DecisionNote { get; set; }

    protected WorkflowConnectionChange()
    {
    }

    public static WorkflowConnectionChange Propose(Guid id, string name, bool removal, string baseUrl, string allowedHost, string? description, string? authHeader, string? authScheme, string? secretProtected, int timeoutSeconds, bool personalData, string reason, string proposedBy, DateTimeOffset now) => new()
    {
        Id = id,
        Name = name,
        Removal = removal,
        BaseUrl = baseUrl,
        AllowedHost = allowedHost,
        Description = description,
        AuthHeader = authHeader,
        AuthScheme = authScheme,
        SecretProtected = secretProtected,
        TimeoutSeconds = timeoutSeconds,
        PersonalData = personalData,
        Reason = reason,
        ProposedBy = proposedBy,
        ProposedAt = now,
        Status = AdapterSettingStatus.Proposed,
    };
}
