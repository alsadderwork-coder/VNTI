using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Workflow;

public sealed record ActivityDefinitionView(Guid Id, string Code, int VersionNumber, string Category, WorkflowBlockStatus Status, ActivityDefinitionBody Body, string? ChangeNote, string CreatedBy, DateTimeOffset CreatedAt, string? SubmittedBy, DateTimeOffset? SubmittedAt, string? PublishedBy, DateTimeOffset? PublishedAt);

public sealed record ActivityDefinitionInput(string Code, ActivityDefinitionBody Body);

/// <summary>The Activities page: built-in operational entries, then every version of the country's own activities.</summary>
public sealed record ActivityCatalogueView(IReadOnlyList<ActivityCatalogueEntry> BuiltIn, IReadOnlyList<ActivityDefinitionView> Country, IReadOnlyList<ActivityCatalogueEntry> Published);

/// <summary>
/// OP item 28: this country's activity catalogue. A supervisor drafts an HTTP, Notification, Document or Additional
/// information activity, submits it with a change note, and a second supervisor publishes it (dual control). Product
/// versions copy the published configuration in when submitted. HTTP activities name a connection, never a secret.
/// </summary>
public sealed class SvcActivityCatalogue(UnitOfWork unitOfWork, SvcAudit audit, NodeSettings node, SvcCountryForms forms, SvcWorkflowHttp http, TimeProvider timeProvider)
{
    public async Task<ActivityCatalogueView> ListAsync(CancellationToken cancellationToken)
    {
        var all = await unitOfWork.Session.Query<WorkflowActivityDefinition>().OrderBy(a => a.Code).ThenByDescending(a => a.VersionNumber).ToListAsync(cancellationToken);
        var published = all.Where(a => a.Status == WorkflowBlockStatus.Published).GroupBy(a => a.Code).Select(g => g.MaxBy(a => a.VersionNumber)!)
            .Select(a => ActivityCatalogue.Entry(a.Code, a.VersionNumber, Body(a))).ToList();
        return new ActivityCatalogueView(ActivityCatalogue.BuiltIns(), all.Select(ToView).ToList(), published);
    }

    public async Task<ActivityDefinitionView> GetAsync(Guid id, CancellationToken cancellationToken) => ToView(await FindAsync(id, cancellationToken));

    public async Task<ActivityDefinitionView> CreateDraftAsync(ActivityDefinitionInput input, string actor, CancellationToken cancellationToken)
    {
        var code = (input.Code ?? string.Empty).Trim();
        var body = Check(code, input.Body, submitting: false);
        var session = unitOfWork.Session;
        var latest = await session.Query<WorkflowActivityDefinition>().Where(a => a.Code == code).OrderByDescending(a => a.VersionNumber).FirstOrDefaultAsync(cancellationToken);
        if (latest is { Status: WorkflowBlockStatus.Draft or WorkflowBlockStatus.AwaitingApproval })
        {
            throw ServiceProblemException.Conflict("draft-exists", $"version {latest.VersionNumber} of {code} is not published yet");
        }

        if (latest is not null && latest.Category != body.Category)
        {
            throw ServiceProblemException.Conflict("category-fixed", "a new version keeps the activity's category");
        }

        var activity = WorkflowActivityDefinition.Create(Guid.CreateVersion7(), node.CountryValue, code, (latest?.VersionNumber ?? 0) + 1, body.Category, ActivityCatalogue.ToJson(body), actor, timeProvider.GetUtcNow());
        await session.SaveAsync(activity, cancellationToken);
        await AuditAsync(actor, "workflow-activity.draft-created", activity, null, cancellationToken);
        return ToView(activity);
    }

    public async Task<ActivityDefinitionView> UpdateDraftAsync(Guid id, ActivityDefinitionBody body, string actor, CancellationToken cancellationToken)
    {
        var activity = await FindAsync(id, cancellationToken);
        if (activity.Status != WorkflowBlockStatus.Draft)
        {
            throw ServiceProblemException.Conflict("not-draft", "only a draft changes");
        }

        var checkedBody = Check(activity.Code, body, submitting: false);
        if (checkedBody.Category != activity.Category)
        {
            throw ServiceProblemException.Conflict("category-fixed", "a draft keeps its category");
        }

        activity.BodyJson = ActivityCatalogue.ToJson(checkedBody);
        await AuditAsync(actor, "workflow-activity.draft-updated", activity, null, cancellationToken);
        return ToView(activity);
    }

    public async Task<ActivityDefinitionView> SubmitAsync(Guid id, string changeNote, string actor, CancellationToken cancellationToken)
    {
        RequireNote(changeNote);
        var activity = await FindAsync(id, cancellationToken);
        if (activity.Status != WorkflowBlockStatus.Draft)
        {
            throw ServiceProblemException.Conflict("not-draft", "only a draft is submitted");
        }

        var body = Body(activity);
        Check(activity.Code, body, submitting: true);
        if (body.Category == ActivityCatalogue.AdditionalInformation && body.Request?.FormCode is { } formCode)
        {
            // ADR-071: the form must exist in this country's library when the activity is submitted.
            try
            {
                await forms.GetAsync(formCode, cancellationToken);
            }
            catch (ServiceProblemException)
            {
                throw ServiceProblemException.Invalid("form", $"form '{formCode}' is not in Workflow > Forms");
            }
        }

        // ADR-071: personal data goes only to a connection approved for it. Said at submission, not first at run time;
        // a connection still awaiting approval is checked again when the product version that uses it is submitted.
        if (body.Category == ActivityCatalogue.Http && body.Http is { } httpStep && httpStep.PersonalFields() is { Count: > 0 } personal
            && (await http.AllAsync(cancellationToken)).TryGetValue(httpStep.Connection, out var connection) && !connection.PersonalData)
        {
            throw ServiceProblemException.Invalid("personal-data", $"connection '{httpStep.Connection}' is not approved to receive personal data ({string.Join(", ", personal.Select(f => f.Name))}); ask for it on Workflow > Connections or send other fields");
        }

        activity.Status = WorkflowBlockStatus.AwaitingApproval;
        activity.ChangeNote = changeNote.Trim();
        activity.SubmittedBy = actor;
        activity.SubmittedAt = timeProvider.GetUtcNow();
        await AuditAsync(actor, "workflow-activity.submitted", activity, activity.ChangeNote, cancellationToken);
        return ToView(activity);
    }

    public async Task<ActivityDefinitionView> ApproveAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var activity = await FindAsync(id, cancellationToken);
        if (activity.Status != WorkflowBlockStatus.AwaitingApproval)
        {
            throw ServiceProblemException.Conflict("not-submitted", "only a submitted activity is published");
        }

        if (activity.SubmittedBy == actor)
        {
            await AuditAsync(actor, "workflow-activity.published", activity, "approver submitted it", cancellationToken, AuditOutcomes.Denied);
            throw ServiceProblemException.Forbidden("dual-control", "a second supervisor must publish the activity");
        }

        activity.Status = WorkflowBlockStatus.Published;
        activity.PublishedBy = actor;
        activity.PublishedAt = timeProvider.GetUtcNow();
        await AuditAsync(actor, "workflow-activity.published", activity, $"submitted by {activity.SubmittedBy}", cancellationToken);
        return ToView(activity);
    }

    public async Task<ActivityDefinitionView> ReturnAsync(Guid id, string reason, string actor, CancellationToken cancellationToken)
    {
        RequireNote(reason);
        var activity = await FindAsync(id, cancellationToken);
        if (activity.Status != WorkflowBlockStatus.AwaitingApproval)
        {
            throw ServiceProblemException.Conflict("not-submitted", "only a submitted activity is returned");
        }

        activity.Status = WorkflowBlockStatus.Draft;
        activity.SubmittedBy = null;
        activity.SubmittedAt = null;
        await AuditAsync(actor, "workflow-activity.returned", activity, reason, cancellationToken);
        return ToView(activity);
    }

    /// <summary>The published body of a catalogue code (a version, or the latest), for expansion at submission and in validation.</summary>
    public async Task<Func<string, int?, ActivityDefinitionBody?>> ResolverAsync(IEnumerable<WorkflowDefinition> workflows, CancellationToken cancellationToken)
    {
        var wanted = workflows.SelectMany(w => w.Steps).Where(s => s.Type == StepTypes.Activity && ActivityCatalogue.IsCatalogueCode(s.Activity)).Select(s => s.Activity!).Distinct(StringComparer.Ordinal).ToList();
        var published = wanted.Count == 0
            ? []
            : await unitOfWork.Session.Query<WorkflowActivityDefinition>().Where(a => wanted.Contains(a.Code) && a.Status == WorkflowBlockStatus.Published).ToListAsync(cancellationToken);
        return (code, version) => published.Where(a => a.Code == code && (version is null || a.VersionNumber == version)).MaxBy(a => a.VersionNumber) is { } found ? Body(found) : null;
    }

    public static ActivityDefinitionBody Body(WorkflowActivityDefinition activity) => ActivityCatalogue.Parse(activity.BodyJson);

    private static ActivityDefinitionBody Check(string code, ActivityDefinitionBody? body, bool submitting)
    {
        if (body is null)
        {
            throw ServiceProblemException.Invalid("body", "the activity's definition is required");
        }

        var problems = ActivityCatalogue.Validate(code, body);
        if (problems.Count > 0 && (submitting || problems.Any(p => p.StartsWith("the code", StringComparison.Ordinal) || p.StartsWith("the category", StringComparison.Ordinal))))
        {
            throw ServiceProblemException.Invalid(submitting ? "activity-invalid" : "activity", string.Join("; ", problems));
        }

        return body;
    }

    private static void RequireNote(string note)
    {
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length is < 3 or > 1000)
        {
            throw ServiceProblemException.Invalid("change-note", "say what changed, 3 to 1000 characters");
        }
    }

    /// <summary>Deletes a draft version (Ahmad 21 Dec 2026); a submitted or published version is kept.</summary>
    public async Task DeleteDraftAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var item = await FindAsync(id, cancellationToken);
        if (item.Status != WorkflowBlockStatus.Draft)
        {
            throw ServiceProblemException.Conflict("not-draft", "only a draft is deleted");
        }

        await unitOfWork.Session.DeleteAsync(item, cancellationToken);
        await AuditAsync(actor, "activity.draft-deleted", item, null, cancellationToken);
    }

    private async Task<WorkflowActivityDefinition> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await unitOfWork.Session.GetAsync<WorkflowActivityDefinition>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("catalogue activity");

    private Task AuditAsync(string actor, string action, WorkflowActivityDefinition activity, string? reason, CancellationToken cancellationToken, string outcome = AuditOutcomes.Succeeded) =>
        audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, action, outcome, node.CountryValue, TargetType: nameof(WorkflowActivityDefinition), TargetId: $"{activity.Code} v{activity.VersionNumber}", Reason: reason), cancellationToken);

    private static ActivityDefinitionView ToView(WorkflowActivityDefinition a) =>
        new(a.Id, a.Code, a.VersionNumber, a.Category, a.Status, Body(a), a.ChangeNote, a.CreatedBy, a.CreatedAt, a.SubmittedBy, a.SubmittedAt, a.PublishedBy, a.PublishedAt);
}
