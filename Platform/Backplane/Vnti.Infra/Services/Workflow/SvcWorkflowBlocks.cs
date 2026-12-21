using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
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

namespace Vnti.Infra.Services.Workflow;

public sealed record WorkflowBlockView(Guid Id, string Code, int VersionNumber, string Name, string? Description, WorkflowBlockStatus Status, IReadOnlyList<WorkflowStep> Steps, string? ChangeNote, string CreatedBy, DateTimeOffset CreatedAt, string? SubmittedBy, DateTimeOffset? SubmittedAt, string? PublishedBy, DateTimeOffset? PublishedAt);

public sealed record WorkflowBlockInput(string Code, string Name, string? Description, IReadOnlyList<WorkflowStep> Steps);

/// <summary>
/// Reusable workflow blocks of this country (ADR-038 C7): drafts, submission with a change note, publication by a
/// second supervisor. Published versions are immutable (also a DB trigger) and are what product versions copy in.
/// </summary>
public sealed class SvcWorkflowBlocks(UnitOfWork unitOfWork, SvcAudit audit, NodeSettings node, TimeProvider timeProvider)
{
    private static readonly System.Text.RegularExpressions.Regex Code = new("^[a-z][a-z0-9-]{1,39}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public async Task<IReadOnlyList<WorkflowBlockView>> ListAsync(CancellationToken cancellationToken) =>
        (await unitOfWork.Session.Query<WorkflowBlock>().OrderBy(b => b.Code).ThenByDescending(b => b.VersionNumber).ToListAsync(cancellationToken)).Select(ToView).ToList();

    public async Task<WorkflowBlockView> GetAsync(Guid id, CancellationToken cancellationToken) => ToView(await FindAsync(id, cancellationToken));

    public async Task<WorkflowBlockView> CreateDraftAsync(WorkflowBlockInput input, string actor, CancellationToken cancellationToken)
    {
        var code = (input.Code ?? string.Empty).Trim();
        if (!Code.IsMatch(code))
        {
            throw ServiceProblemException.Invalid("code", "a block code is 2 to 40 lowercase letters, digits or hyphens");
        }

        CheckText(input);
        var session = unitOfWork.Session;
        var latest = await session.Query<WorkflowBlock>().Where(b => b.Code == code).OrderByDescending(b => b.VersionNumber).FirstOrDefaultAsync(cancellationToken);
        if (latest is { Status: WorkflowBlockStatus.Draft or WorkflowBlockStatus.AwaitingApproval })
        {
            throw ServiceProblemException.Conflict("draft-exists", $"version {latest.VersionNumber} of {code} is not published yet");
        }

        var block = WorkflowBlock.Create(Guid.CreateVersion7(), node.CountryValue, code, (latest?.VersionNumber ?? 0) + 1, input.Name.Trim(), input.Description?.Trim(), Serialize(input.Steps), actor, timeProvider.GetUtcNow());
        await session.SaveAsync(block, cancellationToken);
        await SvcWorkflowLibrary.EnsureAsync(session, node.CountryValue, WorkflowLibraryKinds.Block, code, actor, timeProvider.GetUtcNow(), cancellationToken);
        await AuditAsync(actor, "workflow-block.draft-created", block, null, cancellationToken);
        return ToView(block);
    }

    public async Task<WorkflowBlockView> UpdateDraftAsync(Guid id, WorkflowBlockInput input, string actor, CancellationToken cancellationToken)
    {
        CheckText(input);
        var block = await FindAsync(id, cancellationToken);
        if (block.Status != WorkflowBlockStatus.Draft)
        {
            throw ServiceProblemException.Conflict("not-draft", "only a draft changes");
        }

        block.Name = input.Name.Trim();
        block.Description = input.Description?.Trim();
        block.StepsJson = Serialize(input.Steps);
        await AuditAsync(actor, "workflow-block.draft-updated", block, null, cancellationToken);
        return ToView(block);
    }

    public async Task<WorkflowBlockView> SubmitAsync(Guid id, string changeNote, string actor, CancellationToken cancellationToken)
    {
        RequireNote(changeNote);
        var block = await FindAsync(id, cancellationToken);
        if (block.Status != WorkflowBlockStatus.Draft)
        {
            throw ServiceProblemException.Conflict("not-draft", "only a draft is submitted");
        }

        if (WorkflowBlocks.Validate(Steps(block)) is { Count: > 0 } problems)
        {
            throw ServiceProblemException.Invalid("block-invalid", string.Join("; ", problems));
        }

        block.Status = WorkflowBlockStatus.AwaitingApproval;
        block.ChangeNote = changeNote.Trim();
        block.SubmittedBy = actor;
        block.SubmittedAt = timeProvider.GetUtcNow();
        await AuditAsync(actor, "workflow-block.submitted", block, block.ChangeNote, cancellationToken);
        return ToView(block);
    }

    public async Task<WorkflowBlockView> ApproveAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var block = await FindAsync(id, cancellationToken);
        if (block.Status != WorkflowBlockStatus.AwaitingApproval)
        {
            throw ServiceProblemException.Conflict("not-submitted", "only a submitted block is approved");
        }

        if (block.SubmittedBy == actor)
        {
            await AuditAsync(actor, "workflow-block.published", block, "approver submitted it", cancellationToken, AuditOutcomes.Denied);
            throw ServiceProblemException.Forbidden("dual-control", "a second supervisor must approve the block");
        }

        block.Status = WorkflowBlockStatus.Published;
        block.PublishedBy = actor;
        block.PublishedAt = timeProvider.GetUtcNow();
        await AuditAsync(actor, "workflow-block.published", block, $"submitted by {block.SubmittedBy}", cancellationToken);
        return ToView(block);
    }

    public async Task<WorkflowBlockView> ReturnAsync(Guid id, string reason, string actor, CancellationToken cancellationToken)
    {
        RequireNote(reason);
        var block = await FindAsync(id, cancellationToken);
        if (block.Status != WorkflowBlockStatus.AwaitingApproval)
        {
            throw ServiceProblemException.Conflict("not-submitted", "only a submitted block is returned");
        }

        // The trigger allows a status change on a submitted row; the change note goes with the return.
        block.Status = WorkflowBlockStatus.Draft;
        block.SubmittedBy = null;
        block.SubmittedAt = null;
        await AuditAsync(actor, "workflow-block.returned", block, reason, cancellationToken);
        return ToView(block);
    }

    /// <summary>Deletes a draft version (Ahmad 21 Dec 2026); a submitted or published version is kept.</summary>
    public async Task DeleteDraftAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var block = await FindAsync(id, cancellationToken);
        if (block.Status != WorkflowBlockStatus.Draft)
        {
            throw ServiceProblemException.Conflict("not-draft", "only a draft is deleted");
        }

        var session = unitOfWork.Session;
        await session.DeleteAsync(block, cancellationToken);
        await session.FlushAsync(cancellationToken);
        if (!await session.Query<WorkflowBlock>().AnyAsync(b => b.Code == block.Code, cancellationToken)
            && await SvcWorkflowLibrary.FindAsync(session, WorkflowLibraryKinds.Block, block.Code, cancellationToken) is { } item)
        {
            await session.DeleteAsync(item, cancellationToken);
        }

        await AuditAsync(actor, "workflow-block.draft-deleted", block, null, cancellationToken);
    }

    /// <summary>The published steps of a block version of this country, or null.</summary>
    public async Task<Func<string, int, IReadOnlyList<WorkflowStep>?>> ResolverAsync(WorkflowDefinition workflow, CancellationToken cancellationToken)
    {
        var wanted = workflow.Steps.Where(s => s.Type == StepTypes.Block && s.Block is not null).Select(s => s.Block!).Distinct(StringComparer.Ordinal).ToList();
        var published = wanted.Count == 0
            ? []
            : await unitOfWork.Session.Query<WorkflowBlock>().Where(b => wanted.Contains(b.Code) && b.Status == WorkflowBlockStatus.Published).ToListAsync(cancellationToken);
        return (code, version) => published.FirstOrDefault(b => b.Code == code && b.VersionNumber == version) is { } block ? Steps(block) : null;
    }

    public static IReadOnlyList<WorkflowStep> Steps(WorkflowBlock block) =>
        JsonSerializer.Deserialize<List<WorkflowStep>>(block.StepsJson, ProductDefinition.JsonOptions) ?? [];

    private static string Serialize(IReadOnlyList<WorkflowStep>? steps)
    {
        if (steps is not { Count: > 0 } || steps.Count > WorkflowBlocks.MaxSteps)
        {
            throw ServiceProblemException.Invalid("steps", $"a block has between 1 and {WorkflowBlocks.MaxSteps} steps");
        }

        return JsonSerializer.Serialize(steps, ProductDefinition.JsonOptions);
    }

    private static void CheckText(WorkflowBlockInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 80 || input.Description is { Length: > 500 })
        {
            throw ServiceProblemException.Invalid("name", "name of 1 to 80 characters, description at most 500");
        }
    }

    private static void RequireNote(string note)
    {
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length is < 3 or > 1000)
        {
            throw ServiceProblemException.Invalid("change-note", "say what changed, 3 to 1000 characters");
        }
    }

    private async Task<WorkflowBlock> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await unitOfWork.Session.GetAsync<WorkflowBlock>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("workflow block");

    private Task AuditAsync(string actor, string action, WorkflowBlock block, string? reason, CancellationToken cancellationToken, string outcome = AuditOutcomes.Succeeded) =>
        audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, action, outcome, node.CountryValue, TargetType: nameof(WorkflowBlock), TargetId: $"{block.Code} v{block.VersionNumber}", Reason: reason), cancellationToken);

    private static WorkflowBlockView ToView(WorkflowBlock b) =>
        new(b.Id, b.Code, b.VersionNumber, b.Name, b.Description, b.Status, Steps(b), b.ChangeNote, b.CreatedBy, b.CreatedAt, b.SubmittedBy, b.SubmittedAt, b.PublishedBy, b.PublishedAt);
}
