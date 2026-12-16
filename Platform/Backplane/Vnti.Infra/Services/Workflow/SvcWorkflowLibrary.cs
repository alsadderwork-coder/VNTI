using System.Text.Json;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Workflow;

/// <summary>One product or block with its versions, as AMAN's grouped workflow list.</summary>
public sealed record WorkflowLibraryEntry(
    string Kind,
    string Code,
    string Name,
    bool Active,
    bool Archived,
    IReadOnlyList<string> Classifications,
    int LatestVersion,
    int? PublishedVersion,
    string LatestStatus,
    DateTimeOffset UpdatedAt);

public sealed record LibraryVersionView(Guid Id, int VersionNumber, string Name, string Status, string CreatedBy, DateTimeOffset CreatedAt, string? ChangeNote, string? PublishedBy, DateTimeOffset? PublishedAt);

public sealed record CloneInput(string Code, string? Name);

public sealed record ReasonedInput(string Reason);

public sealed record ClassificationsInput(IReadOnlyList<string> Classifications);

/// <summary>
/// Library operations on products and reusable blocks (ADR-045, as AMAN's SvcSessionWorkflow and SvcFlowActivityBlock):
/// version list per code, new version from any version, clone to a new code, offer or stop offering a product,
/// archive and restore, classifications. Publication keeps its dual control in <see cref="SvcProducts"/> and
/// <see cref="SvcWorkflowBlocks"/>; nothing here changes a submitted version.
/// </summary>
public sealed class SvcWorkflowLibrary(UnitOfWork unitOfWork, SvcAudit audit, NodeSettings node, SvcProducts products, TimeProvider timeProvider)
{
    public const int MaxClassifications = 10;
    public const int MaxClassificationLength = 40;

    public async Task<IReadOnlyList<WorkflowLibraryEntry>> ListAsync(string kind, bool includeArchived, string? classification, CancellationToken cancellationToken)
    {
        RequireKind(kind);
        var session = unitOfWork.Session;
        var items = (await session.Query<WorkflowLibraryItem>().Where(i => i.Kind == kind).ToListAsync(cancellationToken)).ToDictionary(i => i.Code, StringComparer.Ordinal);
        var versions = await VersionsAsync(session, kind, null, cancellationToken);
        var result = new List<WorkflowLibraryEntry>();
        foreach (var group in versions.GroupBy(v => v.Code, StringComparer.Ordinal))
        {
            var item = items.GetValueOrDefault(group.Key);
            var classifications = item is null ? [] : Classifications(item);
            if ((item?.Archived == true && !includeArchived) || (classification is not null && !classifications.Contains(classification, StringComparer.OrdinalIgnoreCase)))
            {
                continue;
            }

            var latest = group.MaxBy(v => v.View.VersionNumber)!;
            var published = group.Where(v => v.View.Status == nameof(ProductVersionStatus.Published)).Select(v => (int?)v.View.VersionNumber).Max();
            result.Add(new WorkflowLibraryEntry(kind, group.Key, latest.View.Name, item?.Active ?? true, item?.Archived ?? false, classifications, latest.View.VersionNumber, published, latest.View.Status, item?.UpdatedAt ?? latest.View.CreatedAt));
        }

        return [.. result.OrderBy(e => e.Code, StringComparer.Ordinal)];
    }

    public async Task<IReadOnlyList<LibraryVersionView>> VersionsAsync(string kind, string code, CancellationToken cancellationToken)
    {
        RequireKind(kind);
        var versions = await VersionsAsync(unitOfWork.Session, kind, code, cancellationToken);
        return versions.Count == 0 ? throw ServiceProblemException.NotFound(kind) : [.. versions.Select(v => v.View).OrderByDescending(v => v.VersionNumber)];
    }

    /// <summary>Every classification in use, for the filter list.</summary>
    public async Task<IReadOnlyList<string>> ClassificationsAsync(CancellationToken cancellationToken) =>
        [.. (await unitOfWork.Session.Query<WorkflowLibraryItem>().ToListAsync(cancellationToken))
            .SelectMany(Classifications).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>A new draft of the same product from any of its versions (AMAN "new version").</summary>
    public async Task<ProductVersionView> NewProductVersionAsync(Guid fromVersionId, string actor, CancellationToken cancellationToken)
    {
        var source = await unitOfWork.Session.GetAsync<ProductVersion>(fromVersionId, cancellationToken) ?? throw ServiceProblemException.NotFound("product version");
        await RequireNotArchivedAsync(WorkflowLibraryKinds.Product, source.ProductCode, cancellationToken);
        var draft = await products.CreateDraftAsync(source.ProductCode, source.Name, source.DefinitionJson, actor, cancellationToken);
        await CopyDesignAsync(source, draft.Id, cancellationToken);
        return draft;
    }

    /// <summary>A new product (version 1, draft) from any version of another (AMAN "clone").</summary>
    public async Task<ProductVersionView> CloneProductAsync(Guid fromVersionId, CloneInput input, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var source = await session.GetAsync<ProductVersion>(fromVersionId, cancellationToken) ?? throw ServiceProblemException.NotFound("product version");
        var code = (input.Code ?? string.Empty).Trim();
        if (await session.Query<ProductVersion>().AnyAsync(p => p.ProductCode == code, cancellationToken))
        {
            throw ServiceProblemException.Conflict("code-taken", $"a product with code {code} exists; choose another code");
        }

        var draft = await products.CreateDraftAsync(code, string.IsNullOrWhiteSpace(input.Name) ? source.Name : input.Name.Trim(), source.DefinitionJson, actor, cancellationToken);
        await CopyDesignAsync(source, draft.Id, cancellationToken);
        var item = await EnsureAsync(session, node.CountryValue, WorkflowLibraryKinds.Product, code, actor, timeProvider.GetUtcNow(), cancellationToken);
        var sourceItem = await FindAsync(session, WorkflowLibraryKinds.Product, source.ProductCode, cancellationToken);
        item.ClassificationsJson = sourceItem?.ClassificationsJson ?? "[]";
        await AuditAsync(actor, "product.cloned", WorkflowLibraryKinds.Product, code, $"from {source.ProductCode} v{source.VersionNumber}", cancellationToken);
        return draft;
    }

    /// <summary>
    /// Offer the product again, or stop offering it (AMAN activate/deactivate): an inactive product takes no new
    /// applications and every home hides it; cases already received carry on under their own version.
    /// </summary>
    public async Task<WorkflowLibraryEntry> SetActiveAsync(string code, bool active, string? reason, string actor, CancellationToken cancellationToken)
    {
        if (!active && string.IsNullOrWhiteSpace(reason))
        {
            throw ServiceProblemException.Invalid("reason-required", "say why the product stops being offered");
        }

        var session = unitOfWork.Session;
        var item = await RequireItemAsync(WorkflowLibraryKinds.Product, code, cancellationToken);
        if (item.Archived)
        {
            throw ServiceProblemException.Conflict("archived", "restore the product before offering it again");
        }

        if (item.Active == active)
        {
            return await EntryAsync(WorkflowLibraryKinds.Product, code, cancellationToken);
        }

        item.Active = active;
        Touch(item, actor);
        await products.AnnounceCurrentAsync(code, withdrawn: !active, cancellationToken);
        await AuditAsync(actor, active ? "product.activated" : "product.deactivated", WorkflowLibraryKinds.Product, code, reason, cancellationToken);
        await session.FlushAsync(cancellationToken);
        return await EntryAsync(WorkflowLibraryKinds.Product, code, cancellationToken);
    }

    /// <summary>Hide from the lists (AMAN archive). A product must stop being offered first; nothing is deleted.</summary>
    public async Task<WorkflowLibraryEntry> SetArchivedAsync(string kind, string code, bool archived, string actor, CancellationToken cancellationToken)
    {
        RequireKind(kind);
        var item = await RequireItemAsync(kind, code, cancellationToken);
        if (archived && kind == WorkflowLibraryKinds.Product && item.Active)
        {
            throw ServiceProblemException.Conflict("still-offered", "stop offering the product before archiving it");
        }

        if (archived && kind == WorkflowLibraryKinds.Block && await BlockInUseAsync(code, cancellationToken) is { } user)
        {
            throw ServiceProblemException.Conflict("block-in-use", $"product {user} still uses this block in a draft or published version");
        }

        item.Archived = archived;
        Touch(item, actor);
        await AuditAsync(actor, archived ? $"{kind}.archived" : $"{kind}.restored", kind, code, null, cancellationToken);
        await unitOfWork.Session.FlushAsync(cancellationToken);
        return await EntryAsync(kind, code, cancellationToken);
    }

    public async Task<WorkflowLibraryEntry> SetClassificationsAsync(string kind, string code, IReadOnlyList<string>? classifications, string actor, CancellationToken cancellationToken)
    {
        RequireKind(kind);
        var clean = (classifications ?? []).Select(c => c?.Trim() ?? string.Empty).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (clean.Count > MaxClassifications || clean.Any(c => c.Length > MaxClassificationLength))
        {
            throw ServiceProblemException.Invalid("classifications", $"at most {MaxClassifications} classifications of at most {MaxClassificationLength} characters");
        }

        var item = await RequireItemAsync(kind, code, cancellationToken);
        item.ClassificationsJson = JsonSerializer.Serialize(clean);
        Touch(item, actor);
        await AuditAsync(actor, $"{kind}.classified", kind, code, string.Join(", ", clean), cancellationToken);
        await unitOfWork.Session.FlushAsync(cancellationToken);
        return await EntryAsync(kind, code, cancellationToken);
    }

    /// <summary>Library row of a product or block, created on first use (versions created before ADR-045 got one in migration 0031).</summary>
    public static async Task<WorkflowLibraryItem> EnsureAsync(ISession session, string countryCode, string kind, string code, string actor, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (await FindAsync(session, kind, code, cancellationToken) is { } existing)
        {
            return existing;
        }

        var item = WorkflowLibraryItem.Create(Guid.CreateVersion7(), countryCode, kind, code, actor, now);
        await session.SaveAsync(item, cancellationToken);
        return item;
    }

    /// <summary>False only for a product that was stopped; a product without a library row is offered.</summary>
    public static async Task<bool> IsOfferedAsync(ISession session, string productCode, CancellationToken cancellationToken) =>
        await FindAsync(session, WorkflowLibraryKinds.Product, productCode, cancellationToken) is not { Active: false };

    public static IReadOnlyList<string> Classifications(WorkflowLibraryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return JsonSerializer.Deserialize<List<string>>(item.ClassificationsJson) ?? [];
    }

    private static Task<WorkflowLibraryItem?> FindAsync(ISession session, string kind, string code, CancellationToken cancellationToken) =>
        session.Query<WorkflowLibraryItem>().SingleOrDefaultAsync(i => i.Kind == kind && i.Code == code, cancellationToken)!;

    private async Task<WorkflowLibraryItem> RequireItemAsync(string kind, string code, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var exists = kind == WorkflowLibraryKinds.Product
            ? await session.Query<ProductVersion>().AnyAsync(p => p.ProductCode == code, cancellationToken)
            : await session.Query<WorkflowBlock>().AnyAsync(b => b.Code == code, cancellationToken);
        return exists
            ? await EnsureAsync(session, node.CountryValue, kind, code, "system", timeProvider.GetUtcNow(), cancellationToken)
            : throw ServiceProblemException.NotFound(kind);
    }

    private async Task RequireNotArchivedAsync(string kind, string code, CancellationToken cancellationToken)
    {
        if (await FindAsync(unitOfWork.Session, kind, code, cancellationToken) is { Archived: true })
        {
            throw ServiceProblemException.Conflict("archived", "restore it before making a new version");
        }
    }

    private async Task<string?> BlockInUseAsync(string blockCode, CancellationToken cancellationToken)
    {
        var live = await unitOfWork.Session.Query<ProductVersion>()
            .Where(p => p.Status != ProductVersionStatus.Retired)
            .Select(p => new { p.ProductCode, p.DefinitionJson })
            .ToListAsync(cancellationToken);
        return live.FirstOrDefault(p => ProductDefinition.Parse(p.DefinitionJson).Workflow.Steps.Any(s => s.Type == StepTypes.Block && s.Block == blockCode))?.ProductCode;
    }

    private async Task CopyDesignAsync(ProductVersion source, Guid draftId, CancellationToken cancellationToken)
    {
        if (source.DesignJson is null)
        {
            return;
        }

        var draft = await unitOfWork.Session.GetAsync<ProductVersion>(draftId, cancellationToken);
        draft.DesignJson = source.DesignJson;
    }

    private async Task<WorkflowLibraryEntry> EntryAsync(string kind, string code, CancellationToken cancellationToken) =>
        (await ListAsync(kind, includeArchived: true, classification: null, cancellationToken)).Single(e => e.Code == code);

    private void Touch(WorkflowLibraryItem item, string actor)
    {
        item.UpdatedBy = actor;
        item.UpdatedAt = timeProvider.GetUtcNow();
    }

    private Task AuditAsync(string actor, string action, string kind, string code, string? reason, CancellationToken cancellationToken) =>
        audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, action, AuditOutcomes.Succeeded, node.CountryValue, TargetType: kind, TargetId: code, Reason: reason), cancellationToken);

    private static void RequireKind(string kind)
    {
        if (kind is not (WorkflowLibraryKinds.Product or WorkflowLibraryKinds.Block))
        {
            throw ServiceProblemException.Invalid("kind", "kind is product or block");
        }
    }

    private static async Task<IReadOnlyList<(string Code, LibraryVersionView View)>> VersionsAsync(ISession session, string kind, string? code, CancellationToken cancellationToken)
    {
        if (kind == WorkflowLibraryKinds.Product)
        {
            var query = session.Query<ProductVersion>();
            if (code is not null)
            {
                query = query.Where(p => p.ProductCode == code);
            }

            return [.. (await query.ToListAsync(cancellationToken)).Select(p => (p.ProductCode, new LibraryVersionView(p.Id, p.VersionNumber, p.Name, p.Status.ToString(), p.CreatedBy, p.CreatedAt, p.ChangeNote, p.PublishedBy, p.PublishedAt)))];
        }

        var blocks = session.Query<WorkflowBlock>();
        if (code is not null)
        {
            blocks = blocks.Where(b => b.Code == code);
        }

        return [.. (await blocks.ToListAsync(cancellationToken)).Select(b => (b.Code, new LibraryVersionView(b.Id, b.VersionNumber, b.Name, b.Status.ToString(), b.CreatedBy, b.CreatedAt, b.ChangeNote, b.PublishedBy, b.PublishedAt)))];
    }
}
