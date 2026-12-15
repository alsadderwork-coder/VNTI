using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Catalogue;
using Vnti.Core.Services;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Audit;
using Vnti.Infra.Messaging;
using Vnti.Infra.Persistence;

namespace Vnti.Infra.Services.Node;

public sealed record ProductVersionView(Guid Id, string ProductCode, int VersionNumber, string Name, ProductVersionStatus Status, string DefinitionJson, DateTimeOffset CreatedAt, string? SubmittedBy, DateTimeOffset? SubmittedAt, DateTimeOffset? PublishedAt, string? PublishedBy);

/// <summary>
/// Product versions of this destination (FR-CAT). A draft may change; publishing validates the
/// definition, retires the previous published version of the same product and announces the new
/// one to the home catalogue. Published definitions are immutable (also enforced by a DB trigger).
/// </summary>
public sealed record PolicySimulationView(Guid VersionId, string ProductCode, int VersionNumber, int? ComparedWithVersion, IReadOnlyList<SimulationResult> Results);

public sealed class SvcProducts(UnitOfWork unitOfWork, SvcAudit audit, NodeSettings node, IMemberDirectory directory, TimeProvider timeProvider)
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

    /// <summary>The legal-basis register and what still blocks go-live (ADR-033 R3), for administrators.</summary>
    public LegalBasisView LegalBasis()
    {
        var register = node.LegalBasis;
        var members = OtherMembers();
        return new LegalBasisView(register.Enrolment, register.Retention, register.CrossBorderTransfer,
            register.Exchange.OrderBy(e => e.Key, StringComparer.Ordinal).ToDictionary(e => e.Key.ToUpperInvariant(), e => e.Value), members, register.GoLiveProblems(members));
    }

    /// <summary>ADR-033 R3: nothing is published while the legal basis is incomplete for the current member list.</summary>
    private void RequireLegalBasis()
    {
        if (node.LegalBasis.GoLiveProblems(OtherMembers()) is { Count: > 0 } missing)
        {
            throw ServiceProblemException.Conflict("legal-basis-incomplete", $"the legal-basis register blocks publication: {string.Join("; ", missing)}");
        }
    }

    private List<string> OtherMembers() => directory.Nodes()
        .Select(Deployments.CountryOf).OfType<string>()
        .Where(c => !string.Equals(c, node.CountryValue, StringComparison.OrdinalIgnoreCase))
        .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

    /// <summary>
    /// First half of dual control (FR-AUD-010): a supervisor submits a valid draft for publication.
    /// The version is frozen from here; a second supervisor approves or returns it.
    /// </summary>
    public async Task<ProductVersionView> RequestPublicationAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var version = await GetDraftAsync(id, cancellationToken);
        var problems = ProductDefinition.Parse(version.DefinitionJson).Validate();
        if (problems.Count > 0)
        {
            throw ServiceProblemException.Invalid("definition-invalid", string.Join("; ", problems));
        }

        RequireLegalBasis();

        var now = timeProvider.GetUtcNow();
        version.Status = ProductVersionStatus.AwaitingApproval;
        version.SubmittedBy = actor;
        version.SubmittedAt = now;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "product.publication-requested", AuditOutcomes.Succeeded, TargetType: nameof(ProductVersion), TargetId: id.ToString(), Reason: $"{version.ProductCode} v{version.VersionNumber}"), cancellationToken);
        return ToView(version);
    }

    /// <summary>Second half of dual control: a different supervisor publishes the submitted version.</summary>
    public async Task<ProductVersionView> ApprovePublicationAsync(Guid id, string approver, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var version = await GetAwaitingAsync(id, cancellationToken);
        if (string.Equals(version.SubmittedBy, approver, StringComparison.Ordinal))
        {
            await audit.AppendAsync(session, new AuditEntry(approver, "product.publication-approved", AuditOutcomes.Denied, TargetType: nameof(ProductVersion), TargetId: id.ToString(), Reason: "approver is the submitter"), cancellationToken);
            throw ServiceProblemException.Forbidden("dual-control", "a second supervisor must approve the publication");
        }

        RequireLegalBasis();
        var definition = ProductDefinition.Parse(version.DefinitionJson);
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
        version.PublishedBy = approver;
        await audit.AppendAsync(session, new AuditEntry(approver, "product.published", AuditOutcomes.Succeeded, TargetType: nameof(ProductVersion), TargetId: id.ToString(), Reason: $"{version.ProductCode} v{version.VersionNumber}, submitted by {version.SubmittedBy}"), cancellationToken);
        await AnnounceAsync(version, definition, now, cancellationToken);
        return ToView(version);
    }

    /// <summary>The second supervisor returns the version to draft with a reason.</summary>
    public async Task<ProductVersionView> ReturnToDraftAsync(Guid id, string actor, string reason, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw ServiceProblemException.Invalid("reason-required", "a reason is required");
        }

        var version = await GetAwaitingAsync(id, cancellationToken);
        version.Status = ProductVersionStatus.Draft;
        version.SubmittedBy = null;
        version.SubmittedAt = null;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "product.publication-returned", AuditOutcomes.Succeeded, TargetType: nameof(ProductVersion), TargetId: id.ToString(), Reason: reason), cancellationToken);
        return ToView(version);
    }

    /// <summary>Sends the current published versions to the home again (after a home catalogue reset).</summary>
    public async Task<int> RepublishAllAsync(CancellationToken cancellationToken)
    {
        var published = await unitOfWork.Session.Query<ProductVersion>().Where(p => p.Status == ProductVersionStatus.Published).ToListAsync(cancellationToken);
        foreach (var version in published)
        {
            await AnnounceAsync(version, ProductDefinition.Parse(version.DefinitionJson), version.PublishedAt!.Value, cancellationToken);
        }

        return published.Count;
    }

    /// <summary>
    /// Runs the synthetic cases against this version and the currently published one (FR-POL-010), so the
    /// author and the approver see the effect of a change before publication. Nothing is stored but the audit entry.
    /// </summary>
    public async Task<PolicySimulationView> SimulateAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var version = await session.GetAsync<ProductVersion>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("product version");
        var current = await session.Query<ProductVersion>()
            .Where(p => p.ProductCode == version.ProductCode && p.Status == ProductVersionStatus.Published && p.Id != version.Id)
            .OrderByDescending(p => p.VersionNumber)
            .FirstOrDefaultAsync(cancellationToken);
        var results = PolicySimulation.Run(ProductDefinition.Parse(version.DefinitionJson), current is null ? null : ProductDefinition.Parse(current.DefinitionJson), timeProvider.GetUtcNow());
        await audit.AppendAsync(session, new AuditEntry(actor, "product.simulated", AuditOutcomes.Succeeded, TargetType: nameof(ProductVersion), TargetId: version.Id.ToString(), Reason: $"{results.Count} synthetic cases, {results.Count(r => r.Changed)} changed against v{current?.VersionNumber.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}"), cancellationToken);
        return new PolicySimulationView(version.Id, version.ProductCode, version.VersionNumber, current?.VersionNumber, results);
    }

    public async Task<bool> AnyAsync(CancellationToken cancellationToken) => await unitOfWork.Session.Query<ProductVersion>().AnyAsync(cancellationToken);

    /// <summary>Announces the version to every member's traveller home service listed in the directory (ADR-031).</summary>
    private async Task AnnounceAsync(ProductVersion version, ProductDefinition definition, DateTimeOffset publishedAt, CancellationToken cancellationToken)
    {
        var publication = new ProductPublishedV1(node.CountryValue, version.ProductCode, version.VersionNumber, version.Name, definition.ToPublication(), publishedAt);
        foreach (var home in directory.HomeServices())
        {
            await unitOfWork.Session.EnqueueAsync(home, MessageTypes.ProductPublished, MessagePurposes.CataloguePublication, version.Id.ToString(), publication, timeProvider.GetUtcNow(), cancellationToken);
        }
    }

    private async Task<ProductVersion> GetAwaitingAsync(Guid id, CancellationToken cancellationToken)
    {
        var version = await unitOfWork.Session.GetAsync<ProductVersion>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("product version");
        return version.Status == ProductVersionStatus.AwaitingApproval
            ? version
            : throw ServiceProblemException.Conflict("not-submitted", "the version is not awaiting approval");
    }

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

    private static ProductVersionView ToView(ProductVersion p) => new(p.Id, p.ProductCode, p.VersionNumber, p.Name, p.Status, p.DefinitionJson, p.CreatedAt, p.SubmittedBy, p.SubmittedAt, p.PublishedAt, p.PublishedBy);
}
