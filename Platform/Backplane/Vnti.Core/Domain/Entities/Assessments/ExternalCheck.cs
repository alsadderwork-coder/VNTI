using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>Result of an external check called by the workflow (screening, SLTD). Unavailable never means clear.</summary>
public class ExternalCheck
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual string CheckKind { get; protected set; } = string.Empty;
    public virtual CheckStatus Status { get; protected set; }
    public virtual string Provider { get; protected set; } = string.Empty;
    public virtual string? ProviderReference { get; protected set; }
    public virtual string ResultCode { get; protected set; } = string.Empty;
    public virtual string? Detail { get; protected set; }
    public virtual DateTimeOffset CompletedAt { get; protected set; }

    protected ExternalCheck()
    {
    }

    public static ExternalCheck Create(Guid id, Guid applicationId, string checkKind, CheckStatus status, string provider, string? providerReference, string resultCode, string? detail, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        CheckKind = checkKind,
        Status = status,
        Provider = provider,
        ProviderReference = providerReference,
        ResultCode = resultCode,
        Detail = detail,
        CompletedAt = now,
    };
}
