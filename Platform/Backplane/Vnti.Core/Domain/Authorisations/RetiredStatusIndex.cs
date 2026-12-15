namespace Vnti.Core.Domain.Authorisations;

/// <summary>
/// A Token Status List position an authorisation no longer uses (ADR-028 lost device). It stays INVALID in
/// the list for good, so every wallet copy issued with it fails verification; the position is never reused.
/// </summary>
public class RetiredStatusIndex
{
    /// <summary>The status list position.</summary>
    public virtual int Id { get; protected set; }
    public virtual Guid AuthorisationId { get; protected set; }
    public virtual string Reason { get; protected set; } = string.Empty;
    public virtual DateTimeOffset RetiredAt { get; protected set; }

    protected RetiredStatusIndex()
    {
    }

    public static RetiredStatusIndex Create(int index, Guid authorisationId, string reason, DateTimeOffset now) => new()
    {
        Id = index,
        AuthorisationId = authorisationId,
        Reason = reason,
        RetiredAt = now,
    };
}
