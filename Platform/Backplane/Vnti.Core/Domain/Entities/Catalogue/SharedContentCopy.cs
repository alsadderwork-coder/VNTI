namespace Vnti.Core.Domain.Entities;

/// <summary>
/// ADR-073: the home service's copy of the operator's published shared content, kept only after its signature verified
/// against the pinned operator content key. One row (id 1); a newer version replaces it.
/// </summary>
public class SharedContentCopy
{
    public virtual int Id { get; protected set; }
    public virtual int VersionNumber { get; set; }
    public virtual string BodyJson { get; set; } = "{}";
    public virtual string SignedBundle { get; set; } = string.Empty;
    public virtual DateTimeOffset PublishedAt { get; set; }
    public virtual DateTimeOffset FetchedAt { get; set; }

    protected SharedContentCopy()
    {
    }

    public static SharedContentCopy Create() => new() { Id = 1 };
}
