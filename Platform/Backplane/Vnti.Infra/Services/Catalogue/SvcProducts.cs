using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Catalogue;

public sealed record ProductVersionView(Guid Id, string ProductCode, int VersionNumber, string Name, ProductVersionStatus Status, string DefinitionJson, DateTimeOffset CreatedAt, string? SubmittedBy, DateTimeOffset? SubmittedAt, DateTimeOffset? PublishedAt, string? PublishedBy, string? ChangeNote = null, string? DesignJson = null, string? CreatedBy = null);

/// <summary>ADR-038 C4: structured validation of a draft definition, with connection and block problems.</summary>
public sealed record WorkflowValidationView(IReadOnlyList<WorkflowIssue> Issues, IReadOnlyList<string> ProductProblems);

public sealed record SimulationCaseView(string Id, string Description);

/// <summary>
/// Product versions of this destination (FR-CAT). A draft may change; publishing validates the
/// definition, retires the previous published version of the same product and announces the new
/// one to the home catalogue. Published definitions are immutable (also enforced by a DB trigger).
/// </summary>
public sealed record PolicySimulationView(Guid VersionId, string ProductCode, int VersionNumber, int? ComparedWithVersion, IReadOnlyList<SimulationResult> Results);

/// <summary>One fee line as the fees page shows it (ADR-040 decision 2): the tax it includes is computed, not stored.</summary>
public sealed record FeeBreakdownLine(string Code, string Label, LocalText? Labels, LocalText? Description, decimal Amount, string AppliesWhen, string Recipient, decimal? TaxRatePercent, decimal TaxIncluded, IReadOnlyList<string> ExemptNationalities, string? AccountCode);

/// <summary>A version's fee breakdown with the operator's platform fee, priced by the same calculator as a real quote.</summary>
public sealed record FeeBreakdownView(
    Guid VersionId,
    string ProductCode,
    string Name,
    int VersionNumber,
    ProductVersionStatus Status,
    string Currency,
    IReadOnlyList<FeeBreakdownLine> Lines,
    FeeBreakdownLine? PlatformLine,
    decimal? PlatformExpeditedAmount,
    string? PlatformNotApplied,
    FeeQuote Standard,
    FeeQuote? Expedited,
    int? MaxEntries,
    int ValidityDays,
    int MaxStayDays);

public sealed class SvcProducts(UnitOfWork unitOfWork, SvcAudit audit, NodeSettings node, IMemberDirectory directory, Workflow.SvcWorkflowBlocks blocks, Workflow.SvcActivityCatalogue activities, Workflow.SvcCountryForms forms, Workflow.SvcCountryLookups lookups, Workflow.SvcRiskMatrices riskMatrices, Workflow.SvcWorkflowHttp http, Core.Services.Payments.IPlatformFeeSource platformFees, TimeProvider timeProvider)
{
    /// <summary>ADR-040: fee breakdown of one version, or of every current and draft version when <paramref name="id"/> is null.</summary>
    public async Task<IReadOnlyList<FeeBreakdownView>> FeesAsync(Guid? id, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var versions = id is { } one
            ? [await session.GetAsync<ProductVersion>(one, cancellationToken) ?? throw ServiceProblemException.NotFound("product version")]
            : (await session.Query<ProductVersion>().Where(p => p.Status != ProductVersionStatus.Retired).OrderBy(p => p.ProductCode).ThenByDescending(p => p.VersionNumber).ToListAsync(cancellationToken));
        var platform = await platformFees.CurrentAsync(cancellationToken);
        var result = new List<FeeBreakdownView>();
        foreach (var version in versions)
        {
            ProductDefinition definition;
            try
            {
                definition = ProductDefinition.Parse(version.DefinitionJson);
            }
            catch (System.Text.Json.JsonException)
            {
                continue;
            }

            result.Add(Breakdown(version, definition, platform));
        }

        return result;
    }

    public static FeeBreakdownView Breakdown(ProductVersion version, ProductDefinition definition, Core.Services.Payments.PlatformFee? platform)
    {
        static decimal TaxIn(decimal amount, decimal? rate) => rate is > 0 ? decimal.Round(amount * rate.Value / (100 + rate.Value), 2, MidpointRounding.ToEven) : 0;
        var lines = definition.Fees.Select(f => new FeeBreakdownLine(f.Code, f.Label, f.Labels, f.Description, decimal.Round(f.Amount, 2, MidpointRounding.ToEven), f.AppliesWhen, FeeRecipients.Of(f.Recipient), f.TaxRatePercent,
            TaxIn(f.Amount, f.TaxRatePercent), f.ExemptNationalities ?? [], f.AccountCode)).ToList();
        var (standard, notApplied) = platform is null ? (FeeCalculator.Quote(definition, false), null) : platform.AddTo(FeeCalculator.Quote(definition, false), false);
        FeeQuote? expedited = null;
        if (definition.ExpediteAvailable)
        {
            (expedited, _) = platform is null ? (FeeCalculator.Quote(definition, true), null) : platform.AddTo(FeeCalculator.Quote(definition, true), true);
        }

        var platformLine = platform is null || notApplied is not null ? null
            : new FeeBreakdownLine(Core.Services.Payments.PlatformFee.LineCode, platform.Label, null, null, platform.Amount, FeeConditions.Always, FeeRecipients.Platform, platform.TaxRatePercent, TaxIn(platform.Amount, platform.TaxRatePercent), [], platform.AccountCode);
        return new FeeBreakdownView(version.Id, version.ProductCode, version.Name, version.VersionNumber, version.Status, definition.Currency, lines, platformLine, platformLine is null ? null : platform!.ExpeditedAmount, notApplied,
            standard, expedited, definition.MaxEntries, definition.ValidityDays, definition.MaxStayDays);
    }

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
        await Workflow.SvcWorkflowLibrary.EnsureAsync(session, node.CountryValue, WorkflowLibraryKinds.Product, productCode, actor, timeProvider.GetUtcNow(), cancellationToken);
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
    public async Task<ProductVersionView> RequestPublicationAsync(Guid id, string actor, string? changeNote, CancellationToken cancellationToken)
    {
        // ADR-038 C3: every submitted version says what changed, like AMAN's version backlog.
        if (string.IsNullOrWhiteSpace(changeNote) || changeNote.Trim().Length is < 3 or > 1000)
        {
            throw ServiceProblemException.Invalid("change-note", "say what changed in this version, 3 to 1000 characters");
        }

        var version = await GetDraftAsync(id, cancellationToken);
        var design = ProductDefinition.Parse(version.DefinitionJson);

        // ADR-038 C7: blocks are copied in now, so this version never changes when a block does (ADR-049: nationality workflows too).
        var (expanded, mainProblems) = await ExpandAsync(design.Workflow, cancellationToken);
        var blockProblems = mainProblems.ToList();
        var variantsChanged = false;
        List<NationalityWorkflow>? variants = null;
        if (design.NationalityWorkflows is { } designed)
        {
            variants = [];
            foreach (var variant in designed)
            {
                var (variantExpanded, variantProblems) = await ExpandAsync(variant.Workflow, cancellationToken);
                blockProblems.AddRange(variantProblems.Select(p => $"{variant.Name}: {p}"));
                variantsChanged |= !ReferenceEquals(variantExpanded, variant.Workflow);
                variants.Add(variant with { Workflow = variantExpanded });
            }
        }

        // ADR-059: the forms named per nationality are copied in from the library now, like blocks.
        var (resolvedForms, missingForms) = await forms.ResolveAsync(design.Forms, cancellationToken);
        blockProblems.AddRange(missingForms.Select(c => $"form '{c}' is not in the forms library"));
        var formsChanged = design.Forms is { Count: > 0 };

        var definition = design with { Workflow = expanded, NationalityWorkflows = variants, Forms = resolvedForms };

        // ADR-072: the lookups the version names are copied in from the library now (active items only), like forms.
        var resolvedLookups = Lookup.Resolve(design.Lookups, definition.LookupNames(), await lookups.ActiveAsync(cancellationToken), SvcTrips.PurposeLookup);
        var lookupsChanged = JsonSerializer.Serialize(resolvedLookups, ProductDefinition.JsonOptions) != JsonSerializer.Serialize(design.Lookups, ProductDefinition.JsonOptions);
        definition = definition with { Lookups = resolvedLookups };
        var connections = await http.AllAsync(cancellationToken);
        var problems = blockProblems.Concat(definition.Validate()).Concat(definition.AllWorkflows().SelectMany(w => ConnectionProblems(w.Workflow, connections))).ToList();
        if (problems.Count > 0)
        {
            throw ServiceProblemException.Invalid("definition-invalid", string.Join("; ", problems));
        }

        RequireLegalBasis();

        var now = timeProvider.GetUtcNow();
        if (!ReferenceEquals(expanded, design.Workflow) || variantsChanged || formsChanged || lookupsChanged)
        {
            version.DesignJson = version.DefinitionJson;
            version.DefinitionJson = definition.ToJson();
        }

        version.ChangeNote = changeNote.Trim();
        version.Status = ProductVersionStatus.AwaitingApproval;
        version.SubmittedBy = actor;
        version.SubmittedAt = now;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "product.publication-requested", AuditOutcomes.Succeeded, TargetType: nameof(ProductVersion), TargetId: id.ToString(), Reason: $"{version.ProductCode} v{version.VersionNumber}: {version.ChangeNote}"), cancellationToken);
        return ToView(version);
    }

    /// <summary>ADR-038 C4: issues of a definition as the designer has it now (drafts may be saved with issues).</summary>
    public async Task<WorkflowValidationView> ValidateAsync(string definitionJson, CancellationToken cancellationToken)
    {
        var design = ParseDefinition(definitionJson);
        var (expanded, blockProblems) = await ExpandAsync(design.Workflow, cancellationToken);
        var (resolvedForms, missingForms) = await forms.ResolveAsync(design.Forms, cancellationToken);
        var issues = design.Workflow.Issues(design.Questions).ToList();
        issues.AddRange(blockProblems.Select(p => new WorkflowIssue(WorkflowIssueCodes.Block, null, p)));
        issues.AddRange(ConnectionProblems(expanded, await http.AllAsync(cancellationToken)).Select(p => new WorkflowIssue(WorkflowIssueCodes.Http, null, p)));
        var workflowMessages = expanded.Validate(design.Questions).Concat(design.Workflow.Validate(design.Questions)).ToHashSet(StringComparer.Ordinal);
        var checkedDesign = design with { Workflow = expanded, Forms = resolvedForms?.Where(f => f.Layout is not null).ToList() };
        checkedDesign = checkedDesign with { Lookups = Lookup.Resolve(design.Lookups, checkedDesign.LookupNames(), await lookups.ActiveAsync(cancellationToken), SvcTrips.PurposeLookup) };
        var productProblems = checkedDesign.Validate().Where(p => !workflowMessages.Contains(p))
            .Concat(missingForms.Select(c => $"form '{c}' is not in the forms library")).ToList();
        return new WorkflowValidationView(issues, productProblems);
    }

    /// <summary>ADR-038 C8: runs the version's workflow against a synthetic case in memory; nothing is stored or sent.</summary>
    public async Task<DryRunResult> DryRunAsync(Guid id, DryRunScript script, string actor, CancellationToken cancellationToken)
    {
        var version = await unitOfWork.Session.GetAsync<ProductVersion>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("product version");
        var design = ProductDefinition.Parse(version.DefinitionJson);
        var (expanded, blockProblems) = await ExpandAsync(design.Workflow, cancellationToken);
        if (blockProblems.Count > 0)
        {
            throw ServiceProblemException.Invalid("definition-invalid", string.Join("; ", blockProblems));
        }

        var definition = design with { Workflow = expanded };
        var now = timeProvider.GetUtcNow();
        var synthetic = PolicySimulation.Cases(definition, null, now).FirstOrDefault(c => c.Id == script.CaseId)
            ?? throw ServiceProblemException.Invalid("case", "unknown synthetic case");
        var result = WorkflowDryRun.Run(definition, synthetic, script, now);
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "product.dry-run", AuditOutcomes.Succeeded, TargetType: nameof(ProductVersion), TargetId: id.ToString(), Reason: $"{version.ProductCode} v{version.VersionNumber}, case {synthetic.Id}: {result.Status}"), cancellationToken);
        return result;
    }

    /// <summary>The synthetic cases a dry run of this version can use.</summary>
    public async Task<IReadOnlyList<SimulationCaseView>> DryRunCasesAsync(Guid id, CancellationToken cancellationToken)
    {
        var version = await unitOfWork.Session.GetAsync<ProductVersion>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("product version");
        return PolicySimulation.Cases(ProductDefinition.Parse(version.DefinitionJson), null, timeProvider.GetUtcNow()).Select(c => new SimulationCaseView(c.Id, c.Description)).ToList();
    }

    /// <summary>ADR-038 C7 blocks, then OP item 28 catalogue activities (also those inside blocks), then ADR-069 risk matrices, copied in.</summary>
    private async Task<(WorkflowDefinition Workflow, IReadOnlyList<string> Problems)> ExpandAsync(WorkflowDefinition workflow, CancellationToken cancellationToken)
    {
        var (withBlocks, problems) = WorkflowBlocks.Expand(workflow, await blocks.ResolverAsync(workflow, cancellationToken));
        if (problems.Count > 0)
        {
            return (withBlocks, problems);
        }

        var (withActivities, activityProblems) = ActivityCatalogue.Expand(withBlocks, await activities.ResolverAsync([withBlocks], cancellationToken));
        if (activityProblems.Count > 0)
        {
            return (withActivities, activityProblems);
        }

        // ADR-069: risk assessment steps that name a library matrix get its published version pinned and copied in.
        return Core.Services.Assessments.RiskMatrices.Expand(withActivities, await riskMatrices.ResolverAsync([withActivities], cancellationToken));
    }

    private IEnumerable<string> ConnectionProblems(WorkflowDefinition workflow, IReadOnlyDictionary<string, Workflow.WorkflowConnection> connections) =>
        workflow.Steps.Where(s => s.Type == StepTypes.Http && s.Http is not null).Select(s => (Step: s, Connection: http.Find(s.Http!.Connection, connections)))
            .Where(x => x.Connection is not { Problem: null } || (x.Step.Http!.PersonalFields().Count > 0 && (!x.Connection.PersonalData || x.Step.Http.Method == "GET")))
            .Select(x => x.Connection is null ? $"step '{x.Step.Id}': connection '{x.Step.Http!.Connection}' is not configured on this node"
                : x.Connection.Problem is { } problem ? $"step '{x.Step.Id}': connection '{x.Connection.Name}' cannot be used: {problem}"
                : x.Step.Http!.Method == "GET" ? $"step '{x.Step.Id}': personal data is sent only in a POST or PUT body"
                : $"step '{x.Step.Id}': connection '{x.Connection.Name}' is not approved to receive personal data");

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
        // ADR-045: a product that is not offered is published quietly; offering it again announces this version.
        if (await Workflow.SvcWorkflowLibrary.IsOfferedAsync(session, version.ProductCode, cancellationToken))
        {
            await AnnounceAsync(version, definition, now, withdrawn: false, cancellationToken);
        }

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
            var offered = await Workflow.SvcWorkflowLibrary.IsOfferedAsync(unitOfWork.Session, version.ProductCode, cancellationToken);
            await AnnounceAsync(version, ProductDefinition.Parse(version.DefinitionJson), version.PublishedAt!.Value, withdrawn: !offered, cancellationToken);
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

    /// <summary>ADR-045: tells every home that the product is offered again, or withdrawn; no-op without a published version.</summary>
    public async Task AnnounceCurrentAsync(string productCode, bool withdrawn, CancellationToken cancellationToken)
    {
        var published = await unitOfWork.Session.Query<ProductVersion>()
            .SingleOrDefaultAsync(p => p.ProductCode == productCode && p.Status == ProductVersionStatus.Published, cancellationToken);
        if (published is not null)
        {
            await AnnounceAsync(published, ProductDefinition.Parse(published.DefinitionJson), published.PublishedAt!.Value, withdrawn, cancellationToken);
        }
    }

    /// <summary>Announces the version to every member's traveller home service listed in the directory (ADR-031).</summary>
    private async Task AnnounceAsync(ProductVersion version, ProductDefinition definition, DateTimeOffset publishedAt, bool withdrawn, CancellationToken cancellationToken)
    {
        // ADR-040: the platform fee in force is copied in, so travellers see an indicative total; the quote stays binding.
        var platform = await platformFees.CurrentAsync(cancellationToken);
        var snapshot = platform is null || !string.Equals(platform.Currency, definition.Currency, StringComparison.OrdinalIgnoreCase) || platform.Amount <= 0
            ? null
            : new PlatformFeeSnapshot(platform.Label, platform.Amount, platform.ExpeditedAmount, platform.Version);
        var publication = new ProductPublishedV1(node.CountryValue, version.ProductCode, version.VersionNumber, version.Name, definition.ToPublication(snapshot), publishedAt, withdrawn);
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

    /// <summary>Deletes a draft version (Ahmad 21 Dec 2026); a submitted or published version is kept. A code with no version left loses its library row.</summary>
    public async Task DeleteDraftAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var version = await GetDraftAsync(id, cancellationToken);
        var session = unitOfWork.Session;
        await session.DeleteAsync(version, cancellationToken);
        await session.FlushAsync(cancellationToken);
        if (!await session.Query<ProductVersion>().AnyAsync(p => p.ProductCode == version.ProductCode, cancellationToken)
            && await Workflow.SvcWorkflowLibrary.FindAsync(session, WorkflowLibraryKinds.Product, version.ProductCode, cancellationToken) is { } item)
        {
            await session.DeleteAsync(item, cancellationToken);
        }

        await audit.AppendAsync(session, new AuditEntry(actor, "product.draft-deleted", AuditOutcomes.Succeeded, TargetType: nameof(ProductVersion), TargetId: id.ToString(), Reason: $"{version.ProductCode} v{version.VersionNumber}"), cancellationToken);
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

    private static ProductVersionView ToView(ProductVersion p) => new(p.Id, p.ProductCode, p.VersionNumber, p.Name, p.Status, p.DefinitionJson, p.CreatedAt, p.SubmittedBy, p.SubmittedAt, p.PublishedAt, p.PublishedBy, p.ChangeNote, p.DesignJson, p.CreatedBy);
}
