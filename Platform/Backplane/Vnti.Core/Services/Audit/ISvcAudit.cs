using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Entities;

namespace Vnti.Core.Services.Audit;

/// <summary>The store's hash-chained audit log (FR-AUD-003): append, verify, read the chain head.</summary>
public interface ISvcAudit
{
    Task<AuditEvent> AppendAsync(AuditEntry entry, CancellationToken cancellationToken = default);

    Task<AuditChainVerification> VerifyAsync(CancellationToken cancellationToken = default);

    Task<AuditChainHeadView> GetHeadAsync(CancellationToken cancellationToken = default);
}

public sealed record AuditChainVerification(bool IsIntact, long EventsChecked, long? FirstBrokenSequence, string? Problem);

public sealed record AuditChainHeadView(long LastSequence, string LastHash);
