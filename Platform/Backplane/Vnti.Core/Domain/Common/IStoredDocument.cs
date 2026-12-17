namespace Vnti.Core.Domain.Common;

/// <summary>
/// A document whose encrypted content is kept either in its own row (<see cref="ContentProtected"/>) or in the
/// country's object storage under <see cref="ContentKey"/> (ADR-058). Never both; neither once the content is removed.
/// </summary>
public interface IStoredDocument
{
    Guid Id { get; }

    /// <summary>The encrypted content held in the database (object storage off, or written before ADR-058).</summary>
    string? ContentProtected { get; set; }

    /// <summary>The object key in the country's bucket; the object holds the same encrypted text.</summary>
    string? ContentKey { get; set; }
}
