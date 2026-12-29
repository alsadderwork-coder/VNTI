namespace Vnti.Core.Domain.Entities;

/// <summary>
/// ADR-083: what the traveller's phone read from the chip of one passport in the passport step, encrypted, for the
/// identity check that follows. The id is the document's. Deleted once the identity check passed, with the document, and
/// at the latest after the retention time.
/// </summary>
public class PassportChipRead
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual string DataProtected { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ReadAt { get; protected set; }

    protected PassportChipRead()
    {
    }

    public static PassportChipRead Create(Guid documentId, Guid travellerId, string dataProtected, DateTimeOffset now) => new()
    {
        Id = documentId,
        TravellerId = travellerId,
        DataProtected = dataProtected,
        ReadAt = now,
    };
}
