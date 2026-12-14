namespace Vnti.Core.Domain.Audit;

/// <summary>What a caller asks to record. The audit service adds id, sequence, time and hashes.</summary>
public sealed record AuditEntry(
    string ActorId,
    string Action,
    string Outcome,
    string? CountryCode = null,
    string? ActorRole = null,
    string? TargetType = null,
    string? TargetId = null,
    string? Reason = null,
    string? Purpose = null,
    string? CorrelationId = null);

public static class AuditOutcomes
{
    public const string Succeeded = "succeeded";
    public const string Denied = "denied";
    public const string Failed = "failed";
}
