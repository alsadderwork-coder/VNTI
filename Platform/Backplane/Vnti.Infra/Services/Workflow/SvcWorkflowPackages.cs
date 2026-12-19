using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Workflow;

public sealed record PackageProduct(string Code, string Name, int SourceVersion, string DefinitionJson, string? DesignJson, IReadOnlyList<string> Classifications);

public sealed record PackageBlock(string Code, string Name, string? Description, int SourceVersion, string StepsJson, IReadOnlyList<string> Classifications);

/// <summary>OP item 30: a catalogue activity version the package's workflows use.</summary>
public sealed record PackageActivity(string Code, int SourceVersion, string Category, ActivityDefinitionBody Body);

/// <summary>OP item 30: a form of the country's forms library the package's workflows or activities name.</summary>
public sealed record PackageForm(string Code, LocalText Name, string? Description, FormLayout Layout);

/// <summary>OP item 30: what the export was made for (AMAN's roots).</summary>
public sealed record PackageRoot(string Kind, string Code, int Version);

/// <summary>
/// A workflow package (ADR-045, in AMAN's export shape since OP item 30: formatVersion, roots, activities,
/// activityBlocks, workflows): service workflows with every dependency they use (catalogue activities, reusable
/// blocks, forms), for moving designs between environments or sharing them with another member country. The checksum
/// detects damage in transit; it is not a signature, and an import only ever creates drafts that pass the importing
/// country's own dual-control publication. Country lookups (legal bases, reasons) are not carried: they change
/// through Country settings.
/// </summary>
public sealed record WorkflowPackage(
    string Format,
    int FormatVersion,
    string Source,
    [property: JsonPropertyName("exportedOnUtc")] DateTimeOffset ExportedAt,
    [property: JsonPropertyName("workflows")] IReadOnlyList<PackageProduct> Products,
    [property: JsonPropertyName("activityBlocks")] IReadOnlyList<PackageBlock> Blocks,
    string Checksum,
    string Kind = WorkflowPackage.KindName,
    string? ExportedBy = null,
    IReadOnlyList<PackageRoot>? Roots = null,
    IReadOnlyList<PackageActivity>? Activities = null,
    IReadOnlyList<PackageForm>? Forms = null)
{
    public const string FormatName = "vnti.workflow-package";
    public const string KindName = "ServiceWorkflow";
    public const int CurrentVersion = 2;
}

public sealed record PackageExportInput(IReadOnlyList<Guid>? ProductVersions, IReadOnlyList<Guid>? BlockVersions);

public static class PackageItemStatus
{
    /// <summary>The code does not exist here.</summary>
    public const string New = "New";

    /// <summary>The latest version here has the same content.</summary>
    public const string Identical = "Identical";

    /// <summary>The code exists here with different content.</summary>
    public const string Conflict = "Conflict";

    /// <summary>Uses a block, catalogue activity, form or HTTP connection that neither the package nor this country has.</summary>
    public const string MissingDependency = "MissingDependency";
}

public static class PackageResolutions
{
    public const string Skip = "skip";

    /// <summary>Create the code (New), or add a draft version to the existing code (Conflict).</summary>
    public const string Import = "import";

    /// <summary>Import under another code; <see cref="PackageResolution.NewCode"/> is required.</summary>
    public const string Rename = "rename";
}

public sealed record PackagePreviewItem(string Kind, string Code, int SourceVersion, string Name, string Status, int? LocalLatestVersion, IReadOnlyList<string> Details, string DefaultResolution);

public sealed record PackagePreview(string Source, DateTimeOffset ExportedAt, IReadOnlyList<PackagePreviewItem> Items);

public sealed record PackageResolution(string Kind, string Code, string Action, string? NewCode = null);

public sealed record PackageImportInput(WorkflowPackage Package, IReadOnlyList<PackageResolution>? Resolutions);

public sealed record PackageImportedItem(string Kind, string SourceCode, string Code, string Result, Guid? DraftId, int? VersionNumber);

public static class PackageKinds
{
    public const string Activity = "activity";
    public const string Form = "form";
}

public sealed class SvcWorkflowPackages(UnitOfWork unitOfWork, SvcAudit audit, NodeSettings node, SvcProducts products, SvcWorkflowBlocks blocks, SvcActivityCatalogue activities, SvcCountryForms forms, SvcWorkflowHttp http, TimeProvider timeProvider)
{
    public const int MaxProducts = 50;
    public const int MaxBlocks = 100;

    public async Task<WorkflowPackage> ExportAsync(PackageExportInput input, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var session = unitOfWork.Session;
        var productIds = input.ProductVersions ?? [];
        var blockIds = input.BlockVersions ?? [];
        if (productIds.Count + blockIds.Count == 0 || productIds.Count > MaxProducts || blockIds.Count > MaxBlocks)
        {
            throw ServiceProblemException.Invalid("selection", $"choose 1 to {MaxProducts} product versions and at most {MaxBlocks} block versions");
        }

        var versions = await session.Query<ProductVersion>().Where(p => productIds.Contains(p.Id)).ToListAsync(cancellationToken);
        var chosenBlocks = await session.Query<WorkflowBlock>().Where(b => blockIds.Contains(b.Id)).ToListAsync(cancellationToken);
        if (versions.Count != productIds.Distinct().Count() || chosenBlocks.Count != blockIds.Distinct().Count())
        {
            throw ServiceProblemException.NotFound("product or block version");
        }

        // The block versions the chosen products use go in too, so the package is complete on its own.
        var used = versions.SelectMany(v => ProductDefinition.Parse(v.DesignJson ?? v.DefinitionJson).Workflow.Steps)
            .Where(s => s.Type == StepTypes.Block && s.Block is not null && s.BlockVersion is not null)
            .Select(s => (Code: s.Block!, Version: s.BlockVersion!.Value)).Distinct().ToList();
        var usedCodes = used.Select(u => u.Code).Distinct().ToList();
        var candidates = usedCodes.Count == 0 ? [] : await session.Query<WorkflowBlock>().Where(b => usedCodes.Contains(b.Code)).ToListAsync(cancellationToken);
        var allBlocks = chosenBlocks.Concat(candidates.Where(b => used.Contains((b.Code, b.VersionNumber)))).DistinctBy(b => b.Id).ToList();

        // OP item 30: the catalogue activities and forms the workflows (and the blocks) use go in too.
        var designs = versions.Select(v => ProductDefinition.Parse(v.DesignJson ?? v.DefinitionJson)).ToList();
        var allSteps = designs.SelectMany(d => d.AllWorkflows().SelectMany(w => w.Workflow.Steps)).Concat(allBlocks.SelectMany(b => Steps(b.StepsJson))).ToList();
        var activityRefs = allSteps.Where(s => s.Type == StepTypes.Activity && ActivityCatalogue.IsCatalogueCode(s.Activity)).Select(s => (Code: s.Activity!, s.ActivityVersion)).Distinct().ToList();
        var activityCodes = activityRefs.Select(a => a.Code).Distinct().ToList();
        var activityRows = activityCodes.Count == 0 ? [] : await session.Query<WorkflowActivityDefinition>().Where(a => activityCodes.Contains(a.Code) && a.Status == WorkflowBlockStatus.Published).ToListAsync(cancellationToken);
        var packageActivities = activityRefs
            .Select(r => activityRows.Where(a => a.Code == r.Code && (r.ActivityVersion is null || a.VersionNumber == r.ActivityVersion)).MaxBy(a => a.VersionNumber))
            .Where(a => a is not null).DistinctBy(a => a!.Id)
            .Select(a => new PackageActivity(a!.Code, a.VersionNumber, a.Category, SvcActivityCatalogue.Body(a))).OrderBy(a => a.Code, StringComparer.Ordinal).ToList();
        var formCodes = designs.SelectMany(d => d.Forms ?? []).Select(f => f.Code)
            .Concat(packageActivities.Select(a => a.Body.Request?.FormCode).OfType<string>()).Select(c => c.ToUpperInvariant()).Distinct().ToList();
        var packageForms = new List<PackageForm>();
        foreach (var formCode in formCodes)
        {
            try
            {
                var form = await forms.GetAsync(formCode, cancellationToken);
                packageForms.Add(new PackageForm(form.Code, form.Name, form.Description, form.Layout));
            }
            catch (ServiceProblemException)
            {
                // A form named but not in the library stays a missing dependency at the importing side.
            }
        }

        var items = await session.Query<WorkflowLibraryItem>().ToListAsync(cancellationToken);
        IReadOnlyList<string> ClassesOf(string kind, string code) => items.FirstOrDefault(i => i.Kind == kind && i.Code == code) is { } item ? SvcWorkflowLibrary.Classifications(item) : [];

        var packageProducts = versions.OrderBy(v => v.ProductCode, StringComparer.Ordinal)
            .Select(v => new PackageProduct(v.ProductCode, v.Name, v.VersionNumber, v.DefinitionJson, v.DesignJson, ClassesOf(WorkflowLibraryKinds.Product, v.ProductCode))).ToList();
        var packageBlocks = allBlocks.OrderBy(b => b.Code, StringComparer.Ordinal).ThenBy(b => b.VersionNumber)
            .Select(b => new PackageBlock(b.Code, b.Name, b.Description, b.VersionNumber, b.StepsJson, ClassesOf(WorkflowLibraryKinds.Block, b.Code))).ToList();
        var package = new WorkflowPackage(WorkflowPackage.FormatName, WorkflowPackage.CurrentVersion, $"node:{node.CountryValue}", timeProvider.GetUtcNow(), packageProducts, packageBlocks, string.Empty,
            ExportedBy: actor, Roots: packageProducts.Select(p => new PackageRoot(WorkflowPackage.KindName, p.Code, p.SourceVersion)).ToList(), Activities: packageActivities, Forms: packageForms);
        package = package with { Checksum = Checksum(package) };
        await audit.AppendAsync(session, new AuditEntry(actor, "workflow.package-exported", AuditOutcomes.Succeeded, node.CountryValue, TargetType: "workflow-package", TargetId: package.Checksum[..16], Reason: $"{packageProducts.Count} products, {packageBlocks.Count} blocks, {packageActivities.Count} activities, {packageForms.Count} forms"), cancellationToken);
        return package;
    }

    public async Task<PackagePreview> PreviewAsync(WorkflowPackage package, CancellationToken cancellationToken)
    {
        Check(package);
        var session = unitOfWork.Session;
        var localProducts = await session.Query<ProductVersion>().ToListAsync(cancellationToken);
        var localBlocks = await session.Query<WorkflowBlock>().ToListAsync(cancellationToken);
        var connections = (await http.AllAsync(cancellationToken)).Keys.ToHashSet(StringComparer.Ordinal);
        var items = new List<PackagePreviewItem>();
        var localActivities = await session.Query<WorkflowActivityDefinition>().ToListAsync(cancellationToken);
        var localForms = (await forms.ListAsync(cancellationToken)).Select(f => f.Code).ToHashSet(StringComparer.Ordinal);

        foreach (var activity in package.Activities ?? [])
        {
            var latest = localActivities.Where(a => a.Code == activity.Code).MaxBy(a => a.VersionNumber);
            var details = new List<string>();
            var status = latest is null ? PackageItemStatus.New
                : ActivityCatalogue.ToJson(SvcActivityCatalogue.Body(latest)) == ActivityCatalogue.ToJson(activity.Body) ? PackageItemStatus.Identical
                : PackageItemStatus.Conflict;
            if (latest is not null && latest.Category != activity.Category)
            {
                details.Add($"{activity.Code} here is a {latest.Category} activity; import under another code");
            }

            if (activity.Body.Http is { } call && !connections.Contains(call.Connection))
            {
                details.Add($"calls connection '{call.Connection}', which is not configured here");
                status = PackageItemStatus.MissingDependency;
            }

            if (activity.Body.Request?.FormCode is { } formCode && !localForms.Contains(formCode.ToUpperInvariant()) && package.Forms?.Any(f => string.Equals(f.Code, formCode, StringComparison.OrdinalIgnoreCase)) != true)
            {
                details.Add($"form {formCode} is neither in the package nor in the forms library here");
                status = PackageItemStatus.MissingDependency;
            }

            items.Add(new PackagePreviewItem(PackageKinds.Activity, activity.Code, activity.SourceVersion, activity.Body.Name.En, status, latest?.VersionNumber, details, DefaultFor(status)));
        }

        foreach (var form in package.Forms ?? [])
        {
            var status = PackageItemStatus.New;
            if (localForms.Contains(form.Code))
            {
                var local = await forms.GetAsync(form.Code, cancellationToken);
                status = JsonSerializer.Serialize(local.Layout with { Version = 1 }, ProductDefinition.JsonOptions) == JsonSerializer.Serialize(form.Layout with { Version = 1 }, ProductDefinition.JsonOptions)
                    ? PackageItemStatus.Identical
                    : PackageItemStatus.Conflict;
            }

            items.Add(new PackagePreviewItem(PackageKinds.Form, form.Code, 1, form.Name.Values.FirstOrDefault() ?? form.Code, status, null,
                status == PackageItemStatus.Conflict ? ["importing replaces the form here (forms have no versions); rename to keep both"] : [], DefaultFor(status)));
        }

        foreach (var block in package.Blocks)
        {
            var latest = localBlocks.Where(b => b.Code == block.Code).MaxBy(b => b.VersionNumber);
            var details = new List<string>();
            var status = latest is null ? PackageItemStatus.New
                : SameSteps(latest.StepsJson, block.StepsJson) ? PackageItemStatus.Identical
                : PackageItemStatus.Conflict;
            if (latest is { Status: WorkflowBlockStatus.Draft or WorkflowBlockStatus.AwaitingApproval } && status == PackageItemStatus.Conflict)
            {
                details.Add($"version {latest.VersionNumber} here is not published yet; import under another code or finish it first");
            }

            foreach (var missing in HttpGaps(Steps(block.StepsJson), connections))
            {
                details.Add(missing);
                status = PackageItemStatus.MissingDependency;
            }

            items.Add(new PackagePreviewItem(WorkflowLibraryKinds.Block, block.Code, block.SourceVersion, block.Name, status, latest?.VersionNumber, details, DefaultFor(status)));
        }

        foreach (var product in package.Products)
        {
            var details = new List<string>();
            ProductDefinition definition;
            try
            {
                definition = ProductDefinition.Parse(product.DesignJson ?? product.DefinitionJson);
            }
            catch (JsonException e)
            {
                items.Add(new PackagePreviewItem(WorkflowLibraryKinds.Product, product.Code, product.SourceVersion, product.Name, PackageItemStatus.MissingDependency, null, [$"definition unreadable: {e.Message}"], PackageResolutions.Skip));
                continue;
            }

            var latest = localProducts.Where(p => p.ProductCode == product.Code).MaxBy(p => p.VersionNumber);
            var status = latest is null ? PackageItemStatus.New
                : SameDefinition(latest.DesignJson ?? latest.DefinitionJson, product.DesignJson ?? product.DefinitionJson) ? PackageItemStatus.Identical
                : PackageItemStatus.Conflict;
            if (latest is { Status: ProductVersionStatus.Draft } && status == PackageItemStatus.Conflict)
            {
                details.Add($"version {latest.VersionNumber} here is still a draft; import under another code or publish it first");
            }

            foreach (var step in definition.Workflow.Steps.Where(s => s.Type == StepTypes.Block && s.Block is not null))
            {
                var inPackage = package.Blocks.Any(b => b.Code == step.Block && b.SourceVersion == step.BlockVersion);
                var here = localBlocks.Any(b => b.Code == step.Block && b.VersionNumber == step.BlockVersion && b.Status == WorkflowBlockStatus.Published);
                if (!inPackage && !here)
                {
                    details.Add($"block {step.Block} v{step.BlockVersion} is neither in the package nor published here");
                    status = PackageItemStatus.MissingDependency;
                }
            }

            foreach (var missing in HttpGaps(definition.Workflow.Steps, connections))
            {
                details.Add(missing);
                status = PackageItemStatus.MissingDependency;
            }

            foreach (var step in definition.AllWorkflows().SelectMany(w => w.Workflow.Steps).Where(s => s.Type == StepTypes.Activity && ActivityCatalogue.IsCatalogueCode(s.Activity)))
            {
                var inPackage = package.Activities?.Any(a => a.Code == step.Activity && (step.ActivityVersion is null || a.SourceVersion == step.ActivityVersion)) == true;
                var here = localActivities.Any(a => a.Code == step.Activity && a.Status == WorkflowBlockStatus.Published && (step.ActivityVersion is null || a.VersionNumber == step.ActivityVersion));
                if (!inPackage && !here)
                {
                    details.Add($"activity {step.Activity} is neither in the package nor published here");
                    status = PackageItemStatus.MissingDependency;
                }
            }

            foreach (var form in definition.Forms ?? [])
            {
                if (!localForms.Contains(form.Code.ToUpperInvariant()) && package.Forms?.Any(f => string.Equals(f.Code, form.Code, StringComparison.OrdinalIgnoreCase)) != true)
                {
                    details.Add($"form {form.Code} is neither in the package nor in the forms library here");
                    status = PackageItemStatus.MissingDependency;
                }
            }

            items.Add(new PackagePreviewItem(WorkflowLibraryKinds.Product, product.Code, product.SourceVersion, product.Name, status, latest?.VersionNumber, details, DefaultFor(status)));
        }

        return new PackagePreview(package.Source, package.ExportedAt, items);
    }

    /// <summary>
    /// Creates drafts only: blocks first, then products, whose block steps are pointed at the local block code and the
    /// version the imported draft will have once published. Any refusal rolls back the whole import.
    /// </summary>
    public async Task<IReadOnlyList<PackageImportedItem>> ImportAsync(PackageImportInput input, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var preview = await PreviewAsync(input.Package, cancellationToken);
        var chosen = (input.Resolutions ?? []).ToDictionary(r => (r.Kind, r.Code), r => r);
        var session = unitOfWork.Session;
        var results = new List<PackageImportedItem>();
        var blockMap = new Dictionary<(string Code, int Version), (string Code, int Version)>();

        PackageResolution Resolve(PackagePreviewItem item)
        {
            var resolution = chosen.GetValueOrDefault((item.Kind, item.Code)) ?? new PackageResolution(item.Kind, item.Code, item.DefaultResolution);
            if (resolution.Action is not (PackageResolutions.Skip or PackageResolutions.Import or PackageResolutions.Rename))
            {
                throw ServiceProblemException.Invalid("resolution", $"{item.Kind} {item.Code}: action is skip, import or rename");
            }

            if (item.Status == PackageItemStatus.MissingDependency && resolution.Action != PackageResolutions.Skip)
            {
                throw ServiceProblemException.Conflict("missing-dependency", $"{item.Kind} {item.Code}: {string.Join("; ", item.Details)}");
            }

            if (resolution.Action == PackageResolutions.Rename && string.IsNullOrWhiteSpace(resolution.NewCode))
            {
                throw ServiceProblemException.Invalid("new-code", $"{item.Kind} {item.Code}: a new code is required to rename");
            }

            return resolution;
        }

        var formMap = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in preview.Items.Where(i => i.Kind == PackageKinds.Form))
        {
            var form = input.Package.Forms!.Single(f => f.Code == item.Code);
            var resolution = Resolve(item);
            if (resolution.Action == PackageResolutions.Skip)
            {
                results.Add(new PackageImportedItem(item.Kind, item.Code, item.Code, PackageResolutions.Skip, null, null));
                continue;
            }

            var code = resolution.Action == PackageResolutions.Rename ? resolution.NewCode!.Trim().ToUpperInvariant() : form.Code;
            await forms.SaveAsync(code, new CountryFormInput(form.Name, form.Description, form.Layout), actor, cancellationToken);
            formMap[form.Code] = code;
            results.Add(new PackageImportedItem(item.Kind, item.Code, code, resolution.Action, null, null));
        }

        var activityMap = new Dictionary<string, (string Code, int Version)>(StringComparer.Ordinal);
        foreach (var item in preview.Items.Where(i => i.Kind == PackageKinds.Activity))
        {
            var activity = input.Package.Activities!.Single(a => a.Code == item.Code && a.SourceVersion == item.SourceVersion);
            var resolution = Resolve(item);
            if (resolution.Action == PackageResolutions.Skip)
            {
                results.Add(new PackageImportedItem(item.Kind, item.Code, item.Code, PackageResolutions.Skip, null, null));
                continue;
            }

            var code = resolution.Action == PackageResolutions.Rename ? resolution.NewCode!.Trim().ToUpperInvariant() : activity.Code;
            var body = activity.Body.Request?.FormCode is { } formCode && formMap.TryGetValue(formCode.ToUpperInvariant(), out var renamedForm)
                ? activity.Body with { Request = activity.Body.Request with { FormCode = renamedForm } }
                : activity.Body;
            var draft = await activities.CreateDraftAsync(new ActivityDefinitionInput(code, body), actor, cancellationToken);
            activityMap[activity.Code] = (draft.Code, draft.VersionNumber);
            results.Add(new PackageImportedItem(item.Kind, item.Code, draft.Code, resolution.Action, draft.Id, draft.VersionNumber));
        }

        WorkflowStep MapActivity(WorkflowStep s) =>
            s.Type == StepTypes.Activity && s.Activity is not null && activityMap.TryGetValue(s.Activity, out var a) ? s with { Activity = a.Code, ActivityVersion = a.Version } : s;

        foreach (var item in preview.Items.Where(i => i.Kind == WorkflowLibraryKinds.Block))
        {
            var block = input.Package.Blocks.Single(b => b.Code == item.Code && b.SourceVersion == item.SourceVersion);
            var resolution = Resolve(item);
            if (resolution.Action == PackageResolutions.Skip)
            {
                if (item.Status == PackageItemStatus.Identical)
                {
                    var local = await session.Query<WorkflowBlock>().Where(b => b.Code == item.Code).OrderByDescending(b => b.VersionNumber).FirstAsync(cancellationToken);
                    blockMap[(block.Code, block.SourceVersion)] = (local.Code, local.VersionNumber);
                }

                results.Add(new PackageImportedItem(item.Kind, item.Code, item.Code, PackageResolutions.Skip, null, null));
                continue;
            }

            var code = resolution.Action == PackageResolutions.Rename ? resolution.NewCode!.Trim() : block.Code;
            var draft = await blocks.CreateDraftAsync(new WorkflowBlockInput(code, block.Name, block.Description, Steps(block.StepsJson).Select(MapActivity).ToList()), actor, cancellationToken);
            blockMap[(block.Code, block.SourceVersion)] = (draft.Code, draft.VersionNumber);
            await ClassifyAsync(WorkflowLibraryKinds.Block, draft.Code, block.Classifications, actor, cancellationToken);
            results.Add(new PackageImportedItem(item.Kind, item.Code, draft.Code, resolution.Action, draft.Id, draft.VersionNumber));
        }

        foreach (var item in preview.Items.Where(i => i.Kind == WorkflowLibraryKinds.Product))
        {
            var product = input.Package.Products.Single(p => p.Code == item.Code && p.SourceVersion == item.SourceVersion);
            var resolution = Resolve(item);
            if (resolution.Action == PackageResolutions.Skip)
            {
                results.Add(new PackageImportedItem(item.Kind, item.Code, item.Code, PackageResolutions.Skip, null, null));
                continue;
            }

            // The designer's form travels as the draft's definition (blocks are expanded again on submission here).
            var definition = ProductDefinition.Parse(product.DesignJson ?? product.DefinitionJson);
            WorkflowDefinition Rewrite(WorkflowDefinition workflow) => workflow with
            {
                Steps = workflow.Steps.Select(s =>
                    s.Type == StepTypes.Block && s.Block is not null && s.BlockVersion is { } v && blockMap.TryGetValue((s.Block, v), out var local)
                        ? s with { Block = local.Code, BlockVersion = local.Version }
                        : MapActivity(s)).ToList(),
            };
            var rewritten = definition with
            {
                Workflow = Rewrite(definition.Workflow),
                NationalityWorkflows = definition.NationalityWorkflows?.Select(n => n with { Workflow = Rewrite(n.Workflow) }).ToList(),
                Forms = definition.Forms?.Select(f => formMap.TryGetValue(f.Code.ToUpperInvariant(), out var renamed) ? f with { Code = renamed } : f).ToList(),
            };
            var code = resolution.Action == PackageResolutions.Rename ? resolution.NewCode!.Trim() : product.Code;
            var draft = await products.CreateDraftAsync(code, product.Name, rewritten.ToJson(), actor, cancellationToken);
            await ClassifyAsync(WorkflowLibraryKinds.Product, draft.ProductCode, product.Classifications, actor, cancellationToken);
            results.Add(new PackageImportedItem(item.Kind, item.Code, draft.ProductCode, resolution.Action, draft.Id, draft.VersionNumber));
        }

        await audit.AppendAsync(session, new AuditEntry(actor, "workflow.package-imported", AuditOutcomes.Succeeded, node.CountryValue, TargetType: "workflow-package", TargetId: input.Package.Checksum.Length >= 16 ? input.Package.Checksum[..16] : input.Package.Checksum, Reason: $"from {input.Package.Source}: {results.Count(r => r.DraftId is not null)} drafts created"), cancellationToken);
        return results;
    }

    /// <summary>SHA-256 over the package content without the checksum field, base64url.</summary>
    public static string Checksum(WorkflowPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        var content = JsonSerializer.SerializeToUtf8Bytes(package with { Checksum = string.Empty }, ProductDefinition.JsonOptions);
        return Convert.ToBase64String(SHA256.HashData(content)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static void Check(WorkflowPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (package.Format != WorkflowPackage.FormatName || package.FormatVersion != WorkflowPackage.CurrentVersion)
        {
            throw ServiceProblemException.Invalid("package-format", $"not a {WorkflowPackage.FormatName} version {WorkflowPackage.CurrentVersion} file (export version 1 files again from their source)");
        }

        if (package.Activities is { Count: > MaxBlocks } || package.Forms is { Count: > MaxBlocks })
        {
            throw ServiceProblemException.Invalid("package-size", $"a package holds at most {MaxBlocks} activities and {MaxBlocks} forms");
        }

        if (package.Products is null || package.Blocks is null || package.Products.Count > MaxProducts || package.Blocks.Count > MaxBlocks)
        {
            throw ServiceProblemException.Invalid("package-size", $"a package holds at most {MaxProducts} products and {MaxBlocks} blocks");
        }

        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Checksum(package)), Encoding.ASCII.GetBytes(package.Checksum ?? string.Empty)))
        {
            throw ServiceProblemException.Invalid("package-checksum", "the package was changed or damaged after export");
        }

        if (package.Products.GroupBy(p => p.Code).Any(g => g.Count() > 1))
        {
            throw ServiceProblemException.Invalid("package-duplicate", "a package holds one version per product");
        }
    }

    private async Task ClassifyAsync(string kind, string code, IReadOnlyList<string> classifications, string actor, CancellationToken cancellationToken)
    {
        var item = await SvcWorkflowLibrary.EnsureAsync(unitOfWork.Session, node.CountryValue, kind, code, actor, timeProvider.GetUtcNow(), cancellationToken);
        if (classifications is { Count: > 0 })
        {
            item.ClassificationsJson = JsonSerializer.Serialize(classifications.Take(SvcWorkflowLibrary.MaxClassifications).ToList());
        }
    }

    private static IEnumerable<string> HttpGaps(IEnumerable<WorkflowStep> steps, IReadOnlySet<string> connections) =>
        steps.Where(s => s.Type == StepTypes.Http && s.Http is not null && !connections.Contains(s.Http.Connection))
            .Select(s => $"step {s.Id} calls connection '{s.Http!.Connection}', which is not configured here")
            .Distinct(StringComparer.Ordinal);

    private static string DefaultFor(string status) => status switch
    {
        PackageItemStatus.New => PackageResolutions.Import,
        _ => PackageResolutions.Skip,
    };

    private static IReadOnlyList<WorkflowStep> Steps(string json) =>
        JsonSerializer.Deserialize<List<WorkflowStep>>(json, ProductDefinition.JsonOptions) ?? [];

    private static bool SameSteps(string a, string b) =>
        JsonSerializer.Serialize(Steps(a), ProductDefinition.JsonOptions) == JsonSerializer.Serialize(Steps(b), ProductDefinition.JsonOptions);

    private static bool SameDefinition(string a, string b) =>
        ProductDefinition.Parse(a).ToJson() == ProductDefinition.Parse(b).ToJson();
}
