using Vnti.Domain.Audit;

namespace Vnti.Application.Audit;

/// <summary>Appends to the store's hash-chained audit log in the caller's transaction or its own.</summary>
public interface IAuditTrail
{
    Task<AuditEvent> AppendAsync(AuditEntry entry, CancellationToken cancellationToken = default);
}

public interface IAuditChainVerifier
{
    Task<AuditChainVerification> VerifyAsync(CancellationToken cancellationToken = default);
}

public sealed record AuditChainVerification(bool IsIntact, long EventsChecked, long? FirstBrokenSequence, string? Problem);

public sealed record AuditChainHeadView(long LastSequence, string LastHash);

public interface IAuditQueries
{
    Task<AuditChainHeadView> GetHeadAsync(CancellationToken cancellationToken = default);
}
