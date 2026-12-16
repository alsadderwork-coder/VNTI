using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>Published product as mirrored in the home catalogue (read-only copy of a node publication).</summary>
public class CatalogueEntry
{
    public virtual Guid Id { get; protected set; }
    public virtual string Destination { get; protected set; } = string.Empty;
    public virtual string ProductCode { get; protected set; } = string.Empty;
    public virtual int ProductVersion { get; protected set; }
    public virtual string Name { get; protected set; } = string.Empty;
    public virtual string PublicationJson { get; protected set; } = string.Empty;
    public virtual bool Current { get; set; }
    public virtual DateTimeOffset PublishedAt { get; protected set; }

    protected CatalogueEntry()
    {
    }

    public static CatalogueEntry Create(Guid id, string destination, string productCode, int productVersion, string name, string publicationJson, DateTimeOffset publishedAt) => new()
    {
        Id = id,
        Destination = destination,
        ProductCode = productCode,
        ProductVersion = productVersion,
        Name = name,
        PublicationJson = publicationJson,
        Current = true,
        PublishedAt = publishedAt,
    };
}
