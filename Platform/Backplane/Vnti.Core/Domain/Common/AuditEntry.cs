using Vnti.Core.Domain.Entities;
namespace Vnti.Core.Domain.Common;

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
