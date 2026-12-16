using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>Per-destination pseudonymous subject id (FR-ID-018). The mapping exists only in the vault.</summary>
public class SubjectMapping
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual string Destination { get; protected set; } = string.Empty;
    public virtual string SubjectId { get; protected set; } = string.Empty;

    protected SubjectMapping()
    {
    }

    public static SubjectMapping Create(Guid id, Guid travellerId, string destination, string subjectId) => new()
    {
        Id = id,
        TravellerId = travellerId,
        Destination = destination,
        SubjectId = subjectId,
    };
}
