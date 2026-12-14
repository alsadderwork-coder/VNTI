using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Catalogue;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Audit;
using Vnti.Infra.Messaging;
using Vnti.Infra.Persistence;

namespace Vnti.Infra.Services.Node;

public sealed record ProductVersionView(Guid Id, string ProductCode, int VersionNumber, string Name, ProductVersionStatus Status, string DefinitionJson, DateTimeOffset CreatedAt, DateTimeOffset? PublishedAt, string? PublishedBy);

/// <summary>
/// Product versions of this destination (FR-CAT). A draft may change; publishing validates the
/// definition, retires the previous published version of the same product and announces the new
/// one to the hub catalogue. Published definitions are immutable (also enforced by a DB trigger).
/// </summary>
public sealed class SvcProducts(UnitOfWork unitOfWork, SvcAudit audit, NodeSettings node, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<ProductVersionView>> ListAsync(CancellationToken cancellationToken) =>
        (await unitOfWork.Session.Query<ProductVersion>()
            .OrderBy(p => p.ProductCode).ThenByDescending(p => p.VersionNumber)
            .ToListAsync(cancellationToken))
        .Select(ToView).ToList();

    public async Task<ProductVersionView> CreateDraftAsync(string productCode, string name, string definitionJson, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(productCode) || productCode.Length > 40 || !productCode.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            throw ServiceProblemException.Invalid("bad-product-code", "product code must be 1 to 40 letters, digits or hyphens");
        }

        var definition = ParseDefinition(definitionJson);
        var session = unitOfWork.Session;
        var latest = await session.Query<ProductVersion>().Where(p => p.ProductCode == productCode)
            .OrderByDescending(p => p.VersionNumber).FirstOrDefaultAsync(cancellationToken);
        if (latest is { Status: ProductVersionStatus.Draft })
        {
            throw ServiceProblemException.Conflict("draft-exists", $"version {latest.VersionNumber} of {productCode} is still a draft; edit or publish it");
        }

        var version = ProductVersion.Create(Guid.CreateVersion7(), node.CountryValue, productCode, (latest?.VersionNumber ?? 0) + 1, name, definition.ToJson(), actor, timeProvider.GetUtcNow());
        await session.SaveAsync(version, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "product.draft-created", AuditOutcomes.Succeeded, TargetType: nameof(ProductVersion), TargetId: version.Id.ToString()), cancellationToken);
        return ToView(version);
    }

    public async Task<ProductVersionView> UpdateDraftAsync(Guid id, string name, string definitionJson, string actor, CancellationToken cancellationToken)
    {
        var version = await GetDraftAsync(id, cancellationToken);
        version.Name = name;
        version.DefinitionJson = ParseDefinition(definitionJson).ToJson();
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "product.draft-updated", AuditOutcomes.Succeeded, TargetType: nameof(ProductVersion), TargetId: id.ToString()), cancellationToken);
        return ToView(version);
    }

    public async Task<ProductVersionView> PublishAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var version = await GetDraftAsync(id, cancellationToken);
        var definition = ProductDefinition.Parse(version.DefinitionJson);
        var problems = definition.Validate();
        if (problems.Count > 0)
        {
            throw ServiceProblemException.Invalid("definition-invalid", string.Join("; ", problems));
        }

        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var previous = await session.Query<ProductVersion>()
            .Where(p => p.ProductCode == version.ProductCode && p.Status == ProductVersionStatus.Published)
            .ToListAsync(cancellationToken);
        foreach (var old in previous)
        {
            old.Status = ProductVersionStatus.Retired;
        }

        version.Status = ProductVersionStatus.Published;
        version.PublishedAt = now;
        version.PublishedBy = actor;
        await audit.AppendAsync(session, new AuditEntry(actor, "product.published", AuditOutcomes.Succeeded, TargetType: nameof(ProductVersion), TargetId: id.ToString(), Reason: $"{version.ProductCode} v{version.VersionNumber}"), cancellationToken);
        await AnnounceAsync(version, definition, now, cancellationToken);
        return ToView(version);
    }

    /// <summary>Sends the current published versions to the hub again (after a hub catalogue reset).</summary>
    public async Task<int> RepublishAllAsync(CancellationToken cancellationToken)
    {
        var published = await unitOfWork.Session.Query<ProductVersion>().Where(p => p.Status == ProductVersionStatus.Published).ToListAsync(cancellationToken);
        foreach (var version in published)
        {
            await AnnounceAsync(version, ProductDefinition.Parse(version.DefinitionJson), version.PublishedAt!.Value, cancellationToken);
        }

        return published.Count;
    }

    public async Task<bool> AnyAsync(CancellationToken cancellationToken) => await unitOfWork.Session.Query<ProductVersion>().AnyAsync(cancellationToken);

    private Task AnnounceAsync(ProductVersion version, ProductDefinition definition, DateTimeOffset publishedAt, CancellationToken cancellationToken) =>
        unitOfWork.Session.EnqueueAsync(
            Deployments.Hub,
            MessageTypes.ProductPublished,
            MessagePurposes.CataloguePublication,
            version.Id.ToString(),
            new ProductPublishedV1(node.CountryValue, version.ProductCode, version.VersionNumber, version.Name, definition.ToPublication(), publishedAt),
            timeProvider.GetUtcNow(),
            cancellationToken);

    private async Task<ProductVersion> GetDraftAsync(Guid id, CancellationToken cancellationToken)
    {
        var version = await unitOfWork.Session.GetAsync<ProductVersion>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("product version");
        return version.Status == ProductVersionStatus.Draft
            ? version
            : throw ServiceProblemException.Conflict("immutable", "a published or retired version cannot change; create a new version");
    }

    private static ProductDefinition ParseDefinition(string json)
    {
        try
        {
            return ProductDefinition.Parse(json);
        }
        catch (JsonException e)
        {
            throw ServiceProblemException.Invalid("definition-unreadable", $"definition is not valid JSON for a product: {e.Message}");
        }
    }

    private static ProductVersionView ToView(ProductVersion p) => new(p.Id, p.ProductCode, p.VersionNumber, p.Name, p.Status, p.DefinitionJson, p.CreatedAt, p.PublishedAt, p.PublishedBy);
}
