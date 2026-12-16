using Vnti.Core.Domain.Constants;
namespace Vnti.Core.Domain.Entities;

/// <summary>Single row per store holding the last sequence and hash; locked to serialise appends.</summary>
public class AuditChainHead
{
    public virtual int Id { get; protected set; }
    public virtual long LastSequence { get; set; }
    public virtual string LastHash { get; set; } = string.Empty;
}
