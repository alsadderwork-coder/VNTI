using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Services.Workflow;
using Vnti.Infra.Settings;
using Vnti.Infra.Storage;

namespace Vnti.Infra.Services.Applications;

public sealed record CaseSummary(Guid Id, string ApplicationNumber, string ApplicantName, string Nationality, string ProductCode, int ProductVersion, bool Expedited, ApplicationStatus Status, DateTimeOffset ReceivedAt, Guid? OpenTaskId, string? ClaimedBy, DateTimeOffset? DecisionDueAt = null, bool Priority = false, string? OpenTaskStep = null, string? RiskLevel = null);

public sealed record FindingView(int Round, AssessmentDimension Dimension, string RuleId, FindingOutcome Outcome, string Explanation, string? EvidenceRef);

public sealed record CheckView(string CheckKind, CheckStatus Status, string ResultCode, string Provider, string? Reference, DateTimeOffset CompletedAt, string? Detail);

public sealed record EventView(ApplicationStatus? From, ApplicationStatus To, string Actor, string? Reason, DateTimeOffset OccurredAt);

public sealed record StepLogView(string StepId, string StepType, string Outcome, string? Detail, DateTimeOffset OccurredAt);

public sealed record RequestView(Guid Id, string Question, InformationRequestStatus Status, DateTimeOffset RequestedAt, DateTimeOffset RespondBy, string? Response, DateTimeOffset? RespondedAt);

public sealed record DecisionView(DecisionOutcome Outcome, bool Automated, string DecidedBy, string ReasonCode, string? ReasonText, int ProductVersionNumber, DateTimeOffset DecidedAt, DecisionStage Stage, string? TravellerNote = null);

public sealed record PaymentView(decimal Amount, string Currency, PaymentStatus Status, DateTimeOffset? CompletedAt, decimal RefundedAmount = 0, decimal RefundRequestedAmount = 0);

public sealed record CaseDetail(
    CaseSummary Summary,
    SubmissionPackageV1? Package,
    IReadOnlyList<FindingView> Findings,
    IReadOnlyList<CheckView> Checks,
    IReadOnlyList<EventView> Events,
    IReadOnlyList<StepLogView> WorkflowLog,
    IReadOnlyList<RequestView> InformationRequests,
    DecisionView? Decision,
    PaymentView? Payment,
    AuthorisationView? Authorisation,
    IReadOnlyList<ScreeningHitView> ScreeningHits,
    CaseRetentionView? Retention = null,
    IReadOnlyList<WaitView>? Waits = null,
    IReadOnlyList<string>? AllowedOutcomes = null,
    DateTimeOffset? TaskDueAt = null,
    IReadOnlyList<CaseAttachmentView>? Attachments = null,
    CaseRiskView? Risk = null,
    CaseSubmissionView? Submission = null,
    IReadOnlyList<CaseAnswerView>? Answers = null,
    IReadOnlyList<Settings.DecisionReason>? DecisionReasons = null,
    bool TravellerNoteAllowed = false,
    IReadOnlyList<PreviousDecisionView>? PreviousDecisions = null);

/// <summary>ADR-059: an answer with the label it was asked with; Form names the applicant form the field came from.</summary>
public sealed record CaseAnswerView(string Id, string Label, string Value, string? Form);

/// <summary>ADR-049 decision 5: this country's risk level of the case and the criteria that matched; never sent to another country.</summary>
public sealed record CaseRiskView(string Level, int Likelihood, int Severity, IReadOnlyList<Vnti.Core.Services.Assessments.RiskMatch> Matched, DateTimeOffset AssessedAt);

/// <summary>
/// ADR-049: the case's part in a submission to several countries, as this country knows it. Stage is the internal
/// status: "firstApproval" when the other destinations wait for this decision, "destination" otherwise.
/// </summary>
public sealed record CaseSubmissionView(string Stage, string? FirstApprovalKind, IReadOnlyList<WaitingDestinationV1> WaitingDestinations, decimal? CollectedForOthers, string? PaidTo, bool CollectedShareRefunded);

/// <summary>A document received with the application (ADR-040); the file itself is fetched one at a time, audited.</summary>
public sealed record CaseAttachmentView(Guid Id, string RequirementCode, string? Label, string FileName, string MediaType, int SizeBytes, string Sha256, DateTimeOffset ReceivedAt, bool Available);

/// <summary>What the run is waiting for (ADR-007): a timer, or an event that the country or the platform signals.</summary>
public sealed record WaitView(string StepId, WorkflowWaitKind Kind, string? EventName, DateTimeOffset? DueAt, DateTimeOffset CreatedAt);

/// <summary>Retention state of a case (FR-AUD-004): legal hold, and when its content was removed.</summary>
public sealed record CaseRetentionView(bool LegalHold, string? LegalHoldReason, DateTimeOffset? ContentRedactedAt);

/// <param name="ReasonCode">ADR-063 (walkthrough item 13): a code from the country's decision reason list for this outcome.</param>
/// <param name="ReasonText">The officer's internal note; it stays at the destination.</param>
/// <param name="TravellerNote">Optional free text the traveller reads with the reason, when the country allows it.</param>
public sealed record DecisionInput(DecisionOutcome Outcome, string ReasonCode, string? ReasonText, string? TravellerNote = null);

/// <summary>
/// Officer case work (FR-OFF, FR-DEC): queue, case view with per-dimension findings and provenance,
/// claim, decide, request information. Every case view is audited with its purpose.
/// </summary>
public sealed class SvcCaseReview(
    UnitOfWork unitOfWork,
    SvcAudit audit,
    SvcCaseStatus caseStatus,
    SvcWorkflowRuntime workflow,
    SvcAuthorisations authorisations,
    TimeProvider timeProvider,
    DocumentContent documents,
    Settings.CountrySettingsCache settings,
    SvcOwnHistory history)
{
    public const int MaxRfiDays = 30;
    public const int MaxTravellerNote = 1000;

    public async Task<IReadOnlyList<CaseSummary>> QueueAsync(ApplicationStatus? status, CancellationToken cancellationToken) =>
        (await QueuePageAsync(status, 1, 200, cancellationToken)).Items;

    /// <summary>One page of the queue in queue order, with the total; size 1 to 200.</summary>
    public async Task<(IReadOnlyList<CaseSummary> Items, int Total)> QueuePageAsync(ApplicationStatus? status, int page, int size, CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        size = Math.Clamp(size, 1, 200);
        var session = unitOfWork.Session;
        var query = session.Query<DestinationApplication>();
        if (status is not null)
        {
            query = query.Where(a => a.Status == status);
        }

        var total = await query.CountAsync(cancellationToken);

        // Soonest decision target first, then the traveller's priority destinations (ADR-028), then expedited, then oldest (FR-PAY-014).
        var applications = await query.OrderBy(a => a.DecisionDueAt == null).ThenBy(a => a.DecisionDueAt).ThenByDescending(a => a.Priority).ThenByDescending(a => a.Expedited).ThenBy(a => a.ReceivedAt).ThenBy(a => a.Id)
            .Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken);
        var ids = applications.Select(a => a.Id).ToList();
        var tasks = await session.Query<ReviewTask>().Where(t => ids.Contains(t.ApplicationId) && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed)).ToListAsync(cancellationToken);
        return (applications.Select(a =>
        {
            var task = tasks.FirstOrDefault(t => t.ApplicationId == a.Id);
            return Summarise(a, task);
        }).ToList(), total);
    }

    public async Task<CaseDetail> GetAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        var task = await session.Query<ReviewTask>().Where(t => t.ApplicationId == id && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed)).FirstOrDefaultAsync(cancellationToken);
        var findings = await session.Query<AssessmentFinding>().Where(f => f.ApplicationId == id).OrderByDescending(f => f.Round).ThenBy(f => f.Dimension).ToListAsync(cancellationToken);
        var checks = await session.Query<ExternalCheck>().Where(c => c.ApplicationId == id).OrderBy(c => c.CompletedAt).ToListAsync(cancellationToken);
        var events = await session.Query<ApplicationEvent>().Where(e => e.ApplicationId == id).OrderBy(e => e.OccurredAt).ToListAsync(cancellationToken);
        var instance = await session.Query<WorkflowInstance>().SingleOrDefaultAsync(i => i.ApplicationId == id, cancellationToken);
        var log = instance is null ? [] : await session.Query<WorkflowStepLog>().Where(l => l.InstanceId == instance.Id).OrderBy(l => l.OccurredAt).ToListAsync(cancellationToken);
        var requests = await session.Query<InformationRequest>().Where(r => r.ApplicationId == id).OrderBy(r => r.RequestedAt).ToListAsync(cancellationToken);
        var decision = await session.Query<Decision>().Where(d => d.ApplicationId == id).OrderByDescending(d => d.DecidedAt).FirstOrDefaultAsync(cancellationToken);
        var payment = await session.Query<PaymentOrder>().SingleOrDefaultAsync(p => p.ApplicationId == id, cancellationToken);
        var authorisation = await session.Query<Authorisation>().SingleOrDefaultAsync(a => a.ApplicationId == id, cancellationToken);

        var hits = await session.Query<ScreeningHit>().Where(h => h.ApplicationId == id).OrderBy(h => h.ObservedAt).ToListAsync(cancellationToken);
        var waits = await workflow.OpenWaitsAsync(id, cancellationToken);
        var countrySettings = (await settings.GetAsync(cancellationToken)).Body;
        await audit.AppendAsync(session, new AuditEntry(actor, "application.viewed", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), TargetId: id.ToString(), Purpose: MessagePurposes.ApplicationProcessing), cancellationToken);

        return new CaseDetail(
            Summarise(application, task),
            application.ContentRedactedAt is null ? caseStatus.ReadPackage(application) : null,
            findings.Select(f => new FindingView(f.Round, f.Dimension, f.RuleId, f.Outcome, f.Explanation, f.EvidenceRef)).ToList(),
            checks.Select(c => new CheckView(c.CheckKind, c.Status, c.ResultCode, c.Provider, c.ProviderReference, c.CompletedAt, c.Detail)).ToList(),
            events.Select(e => new EventView(e.FromStatus, e.ToStatus, e.Actor, e.Reason, e.OccurredAt)).ToList(),
            log.Select(l => new StepLogView(l.StepId, l.StepType, l.Outcome, l.Detail, l.OccurredAt)).ToList(),
            requests.Select(r => new RequestView(r.Id, r.Question, r.Status, r.RequestedAt, r.RespondBy, r.Response, r.RespondedAt)).ToList(),
            decision is null ? null : new DecisionView(decision.Outcome, decision.Automated, decision.DecidedBy, decision.ReasonCode, decision.ReasonText, decision.ProductVersionNumber, decision.DecidedAt, decision.Stage, decision.TravellerNote),
            payment is null ? null : new PaymentView(payment.Amount, payment.Currency, payment.Status, payment.CompletedAt, payment.RefundedAmount, payment.RefundRequestedAmount),
            authorisation is null ? null : new AuthorisationView(authorisation.Id, authorisation.AuthorisationNumber, authorisation.ApplicationId, application.ApplicationNumber, authorisation.ProductCode, authorisation.Status, authorisation.ValidFrom, authorisation.ValidUntil, authorisation.IssuedAt, BorderSyncView.Of(authorisation), authorisation.FastTrack),
            hits.Select(h => new ScreeningHitView(h.Id, h.Source, h.SourceKind, h.ListVersion, h.MatchType, h.Confidence, h.MatchAttributes, h.ObservedAt, h.Status, h.ResolvedBy, h.Resolution, h.ResolvedAt, h.MatchedName)).ToList(),
            new CaseRetentionView(application.LegalHold, application.LegalHoldReason, application.ContentRedactedAt),
            waits.Select(w => new WaitView(w.StepId, w.Kind, w.EventName, w.DueAt, w.CreatedAt)).ToList(),
            application.ContentRedactedAt is null ? await workflow.AllowedOutcomesAsync(application, cancellationToken) : null,
            task?.DueAt,
            await AttachmentsAsync(application, cancellationToken),
            application.RiskLevel is null ? null : new CaseRiskView(application.RiskLevel, application.RiskLikelihood ?? 1, application.RiskSeverity ?? 1,
                application.RiskJson is null ? [] : System.Text.Json.JsonSerializer.Deserialize<List<Vnti.Core.Services.Assessments.RiskMatch>>(application.RiskJson, RiskJson) ?? [], application.RiskAssessedAt ?? application.ReceivedAt),
            SubmissionOf(application, application.ContentRedactedAt is null ? caseStatus.ReadPackage(application) : null),
            application.ContentRedactedAt is null ? await AnswersAsync(application, caseStatus.ReadPackage(application), cancellationToken) : null,
            // ADR-063 (walkthrough item 13): the reasons the officer picks from and whether a note to the traveller is allowed.
            (countrySettings.CaseHandling ?? new Settings.CaseHandlingSettings()).Reasons,
            (countrySettings.Applications ?? new Settings.ApplicationPreferences()).TravellerNoteFreeText,
            // ADR-063 (walkthrough item 5): this country's own earlier decisions on the person.
            await history.ForAsync(application, cancellationToken));
    }

    /// <summary>ADR-059: the answers labelled from the pinned version: its questions, then the applicant's form fields.</summary>
    private async Task<IReadOnlyList<CaseAnswerView>?> AnswersAsync(DestinationApplication application, SubmissionPackageV1? package, CancellationToken cancellationToken)
    {
        if (package?.Answers is not { Count: > 0 } answers)
        {
            return null;
        }

        var version = await unitOfWork.Session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
        ProductDefinition? definition = null;
        try
        {
            definition = version is null ? null : ProductDefinition.Parse(version.DefinitionJson);
        }
        catch (System.Text.Json.JsonException)
        {
        }

        var form = definition?.FormFor(application.Nationality);
        var formIds = form?.Layout?.Controls().Select(c => c.Id).ToHashSet(StringComparer.Ordinal) ?? [];
        var questions = definition?.QuestionsFor(application.Nationality) ?? [];
        var ordered = questions.Where(q => answers.ContainsKey(q.Id)).Select(q => new CaseAnswerView(q.Id, q.Label, Display(definition!, q, answers[q.Id]), formIds.Contains(q.Id) ? form!.Code : null)).ToList();
        ordered.AddRange(answers.Where(a => questions.All(q => q.Id != a.Key)).Select(a => new CaseAnswerView(a.Key, a.Key, a.Value, null)));
        return ordered;
    }

    private static string Display(ProductDefinition definition, QuestionDefinition question, string value) =>
        question.Kind == QuestionDefinition.Choice && definition.Lookups?.GetValueOrDefault(question.Lookup ?? string.Empty)?.FirstOrDefault(o => o.Code == value) is { } option
            ? $"{option.Label.For(definition.ContentLanguage, definition.ContentLanguage)} ({value})"
            : value;

    private static readonly System.Text.Json.JsonSerializerOptions RiskJson = new(System.Text.Json.JsonSerializerDefaults.Web);

    private static CaseSubmissionView? SubmissionOf(DestinationApplication application, SubmissionPackageV1? package)
    {
        var prepaid = application.PrepaidJson is null ? null : System.Text.Json.JsonSerializer.Deserialize<PrepaidV1>(application.PrepaidJson, Messaging.Outbox.JsonOptions);
        if (package?.FirstApproval is null && prepaid is null)
        {
            return null;
        }

        return new CaseSubmissionView(package?.FirstApproval is null ? "destination" : "firstApproval", package?.FirstApproval?.Kind, package?.FirstApproval?.Destinations ?? [],
            application.MemberShare, prepaid?.Collector, application.MemberShareRefundedAt is not null);
    }

    private async Task<IReadOnlyList<CaseAttachmentView>> AttachmentsAsync(DestinationApplication application, CancellationToken cancellationToken)
    {
        var rows = await unitOfWork.Session.Query<CaseAttachment>().Where(a => a.ApplicationId == application.Id).OrderBy(a => a.RequirementCode).ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return [];
        }

        var product = await unitOfWork.Session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
        var requirements = product is null ? [] : ProductDefinition.Parse(product.DefinitionJson).Attachments ?? [];
        return rows.Select(a => new CaseAttachmentView(a.Id, a.RequirementCode, requirements.FirstOrDefault(r => r.Code == a.RequirementCode)?.Label.For(null), a.FileName, a.MediaType, a.SizeBytes, a.Sha256, a.ReceivedAt, DocumentContent.Has(a))).ToList();
    }

    /// <summary>ADR-040: one received document, for an officer of this destination. Every opening is audited.</summary>
    public async Task<(string FileName, string MediaType, byte[] Content)> OpenAttachmentAsync(Guid applicationId, Guid attachmentId, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var attachment = await session.GetAsync<CaseAttachment>(attachmentId, cancellationToken);
        if (attachment is null || attachment.ApplicationId != applicationId)
        {
            throw ServiceProblemException.NotFound("attachment");
        }

        if (!DocumentContent.Has(attachment))
        {
            throw ServiceProblemException.Conflict("attachment-removed", "the document was removed under the retention policy");
        }

        var stored = await documents.GetAsync(attachment, cancellationToken)
            ?? throw ServiceProblemException.Conflict("attachment-missing", "the stored copy of this document cannot be read");

        await audit.AppendAsync(session, new AuditEntry(actor, "application.attachment-opened", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), TargetId: applicationId.ToString(), Reason: $"{attachment.RequirementCode}: {attachment.FileName}", Purpose: MessagePurposes.ApplicationProcessing), cancellationToken);
        return (attachment.FileName, attachment.MediaType, Convert.FromBase64String(caseStatus.Protector.Unprotect(stored)));
    }

    public async Task ClaimAsync(Guid applicationId, string actor, string role, CancellationToken cancellationToken)
    {
        var task = await OpenTaskAsync(applicationId, cancellationToken);
        var held = new List<string> { role };
        if (Guid.TryParse(actor, out var actorId) && await AccessResolver.AttributesAsync(unitOfWork.Session, actorId, cancellationToken) is { } access)
        {
            // ADR-055: roles held on top of the main role count for a task's role too.
            held.AddRange(AccessResolver.Parse(access.ExtraRolesJson));
        }

        if (!held.Contains(task.RequiredRole) && !held.Contains(Core.Services.Security.Roles.Supervisor) && !held.Contains(Core.Services.Security.Roles.TechnicalAdmin))
        {
            throw new ServiceProblemException(ProblemKind.Forbidden, "role", $"this task needs the {task.RequiredRole} role");
        }

        if (task.Status == ReviewTaskStatus.Claimed && task.ClaimedBy != actor)
        {
            throw ServiceProblemException.Conflict("claimed", "another officer has claimed this case");
        }

        task.Status = ReviewTaskStatus.Claimed;
        task.ClaimedBy = actor;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "review-task.claimed", AuditOutcomes.Succeeded, TargetType: nameof(ReviewTask), TargetId: task.Id.ToString()), cancellationToken);
    }

    /// <summary>ADR-055: the person who claimed a case lets go of it, for example to refer a case above their risk limit.</summary>
    public async Task ReleaseAsync(Guid applicationId, string actor, CancellationToken cancellationToken)
    {
        var task = await OpenTaskAsync(applicationId, cancellationToken);
        if (task.Status != ReviewTaskStatus.Claimed || task.ClaimedBy != actor)
        {
            throw ServiceProblemException.Conflict("not-claimed-by-you", "only the person who claimed the case can release it");
        }

        task.Status = ReviewTaskStatus.Open;
        task.ClaimedBy = null;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "review-task.released", AuditOutcomes.Succeeded, TargetType: nameof(ReviewTask), TargetId: task.Id.ToString()), cancellationToken);
    }

    public async Task DecideAsync(Guid applicationId, DecisionInput input, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.ReasonCode))
        {
            throw ServiceProblemException.Invalid("reason-required", "a reason code is required");
        }

        if (input.Outcome == DecisionOutcome.Refuse && string.IsNullOrWhiteSpace(input.ReasonText))
        {
            throw ServiceProblemException.Invalid("explanation-required", "a refusal needs an explanation (SRS 9.2 explainability)");
        }

        // ADR-063 (walkthrough item 13): the reason comes from this country's list for the outcome; the traveller note
        // only where the country allows free text to the traveller.
        var countrySettings = (await settings.GetAsync(cancellationToken)).Body;
        var outcomeName = input.Outcome == DecisionOutcome.Grant ? Settings.DecisionReason.Grant : Settings.DecisionReason.Refuse;
        var reason = (countrySettings.CaseHandling ?? new Settings.CaseHandlingSettings()).Reasons.FirstOrDefault(r => r.Code == input.ReasonCode && r.Outcome == outcomeName)
            ?? throw ServiceProblemException.Invalid("reason-unknown", $"'{input.ReasonCode}' is not a {outcomeName} reason in this country's list");
        var travellerNote = string.IsNullOrWhiteSpace(input.TravellerNote) ? null : input.TravellerNote.Trim();
        if (travellerNote is not null && (countrySettings.Applications ?? new Settings.ApplicationPreferences()).TravellerNoteFreeText is false)
        {
            throw ServiceProblemException.Invalid("traveller-note-not-allowed", "this country does not send free text to the traveller");
        }

        if (travellerNote is { Length: > MaxTravellerNote })
        {
            throw ServiceProblemException.Invalid("traveller-note-too-long", $"the note to the traveller is at most {MaxTravellerNote} characters");
        }

        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(applicationId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        var reconsideration = application.Status == ApplicationStatus.UnderReconsideration;
        if (application.Status != ApplicationStatus.UnderReview && !reconsideration && !(application.Status == ApplicationStatus.InformationRequested && input.Outcome == DecisionOutcome.Refuse))
        {
            throw ServiceProblemException.Conflict("not-reviewable", $"an application in {application.Status} cannot be decided");
        }

        if (!reconsideration)
        {
            await workflow.RequireOutcomeAsync(application, input.Outcome == DecisionOutcome.Grant ? HumanOutcomes.Grant : HumanOutcomes.Refuse, cancellationToken);
        }

        var task = await session.Query<ReviewTask>().Where(t => t.ApplicationId == applicationId && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed)).FirstOrDefaultAsync(cancellationToken);
        if (task is { Status: ReviewTaskStatus.Claimed } && task.ClaimedBy != actor)
        {
            throw ServiceProblemException.Conflict("claimed", "another officer has claimed this case");
        }

        // ADR-055 (AMAN's maximum approval risk): a person may grant only cases up to their risk ceiling; refusing and
        // referring stay open to them, so a case above it goes to someone allowed to grant it.
        if (input.Outcome == DecisionOutcome.Grant && Guid.TryParse(actor, out var actorId)
            && await AccessResolver.AttributesAsync(session, actorId, cancellationToken) is { MaxGrantRisk: { } ceiling }
            && RiskLevels.Above(application.RiskLevel, ceiling))
        {
            await audit.AppendAsync(session, new AuditEntry(actor, "application.decided", AuditOutcomes.Denied, TargetType: nameof(DestinationApplication), TargetId: applicationId.ToString(), Reason: $"risk {application.RiskLevel} above the person's grant limit {ceiling}"), cancellationToken);
            throw ServiceProblemException.Forbidden("risk-above-limit", $"this case is {application.RiskLevel} risk; you may grant up to {ceiling}. Refer it to someone allowed to grant it.");
        }

        if (reconsideration)
        {
            // A reconsideration is decided by someone other than the person who refused (FR-APP-014).
            var initial = await session.Query<Decision>().SingleAsync(d => d.ApplicationId == applicationId && d.Stage == DecisionStage.Initial, cancellationToken);
            if (initial.DecidedBy == actor)
            {
                throw ServiceProblemException.Forbidden("same-decider", "the officer who refused cannot decide the reconsideration");
            }
        }

        var now = timeProvider.GetUtcNow();
        if (task is not null)
        {
            task.Status = ReviewTaskStatus.Completed;
            task.CompletedAt = now;
        }

        var stage = reconsideration ? DecisionStage.Reconsideration : DecisionStage.Initial;
        var decision = Decision.Create(Guid.CreateVersion7(), applicationId, input.Outcome, automated: false, actor, input.ReasonCode, input.ReasonText, application.ProductVersionNumber, now, stage);
        decision.TravellerNote = travellerNote;
        await session.SaveAsync(decision, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "application.decided", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), TargetId: applicationId.ToString(), Reason: $"{stage} {input.Outcome}: {input.ReasonCode}"), cancellationToken);
        if (!reconsideration)
        {
            await workflow.CompleteHumanTaskAsync(applicationId, input.Outcome.ToString().ToLowerInvariant(), cancellationToken);
        }

        if (input.Outcome == DecisionOutcome.Grant)
        {
            var product = await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
            await authorisations.GrantAsync(application, ProductDefinition.Parse(product.DefinitionJson), caseStatus.ReadPackage(application), actor, input.ReasonCode, cancellationToken, reason.Label, travellerNote);
            return;
        }

        // The traveller sees the reason's label and any note to them; the officer's internal note stays in the node.
        var refusedProduct = await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
        var days = ProductDefinition.Parse(refusedProduct.DefinitionJson).ReconsiderationDays;
        await caseStatus.MoveAsync(application, ApplicationStatus.Refused, actor, input.ReasonCode, cancellationToken, new StatusExtras(
            NextAction: reconsideration
                ? "The destination confirmed the refusal on reconsideration. The decision letter states any further appeal route."
                : days is null
                    ? "The destination refused this application. The decision letter states how to seek review."
                    : $"The destination refused this application. You may ask for reconsideration within {days} days.",
            ReasonCode: input.ReasonCode,
            ReasonLabel: reason.Label,
            TravellerNote: travellerNote));
    }

    /// <summary>
    /// The traveller asks for reconsideration of a refusal (FR-APP-014). Offered only when the
    /// product version sets a window, once per application, and inside the window. A supervisor
    /// task is opened; the original decider may not decide it.
    /// </summary>
    public async Task RequestReconsiderationAsync(ReconsiderationRequestV1 request, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.Query<DestinationApplication>().SingleOrDefaultAsync(a => a.HomeDraftId == request.DraftId, cancellationToken);
        if (application is null)
        {
            return;
        }

        var product = await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
        var days = ProductDefinition.Parse(product.DefinitionJson).ReconsiderationDays;
        var now = timeProvider.GetUtcNow();
        var already = await session.Query<ApplicationEvent>().AnyAsync(e => e.ApplicationId == application.Id && e.ToStatus == ApplicationStatus.UnderReconsideration, cancellationToken);
        var reason = application.Status != ApplicationStatus.Refused ? "not refused"
            : days is null ? "this product offers no reconsideration"
            : already ? "reconsideration already requested"
            : application.DecidedAt is { } decided && now > decided.AddDays(days.Value) ? "the reconsideration window has closed"
            : null;
        if (reason is not null)
        {
            await audit.AppendAsync(session, new AuditEntry("applicant", "application.reconsideration-requested", AuditOutcomes.Denied, TargetType: nameof(DestinationApplication), TargetId: application.Id.ToString(), Reason: reason), cancellationToken);
            await caseStatus.NotifyHomeAsync(application, new StatusExtras(NextAction: $"Reconsideration not opened: {reason}."), cancellationToken);
            return;
        }

        var instance = await session.Query<WorkflowInstance>().SingleAsync(i => i.ApplicationId == application.Id, cancellationToken);
        await session.SaveAsync(ReviewTask.Create(Guid.CreateVersion7(), application.Id, instance.Id, "reconsideration", Core.Services.Security.Roles.Supervisor, now), cancellationToken);
        await caseStatus.MoveAsync(application, ApplicationStatus.UnderReconsideration, "applicant", Truncate(request.Grounds, 4000), cancellationToken, new StatusExtras(
            NextAction: "A supervisor who was not part of the first decision is reconsidering your application."));
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];

    public async Task RequestInformationAsync(Guid applicationId, string question, int respondWithinDays, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(question) || question.Length > 2000)
        {
            throw ServiceProblemException.Invalid("question", "a question of up to 2000 characters is required");
        }

        if (respondWithinDays is < 1 or > MaxRfiDays)
        {
            throw ServiceProblemException.Invalid("respond-within", $"respond within 1 to {MaxRfiDays} days");
        }

        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(applicationId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        await workflow.RequireOutcomeAsync(application, HumanOutcomes.RequestInformation, cancellationToken);
        var task = await OpenTaskAsync(applicationId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        task.Status = ReviewTaskStatus.Completed;
        task.CompletedAt = now;
        var request = InformationRequest.Create(Guid.CreateVersion7(), applicationId, question, actor, now, now.AddDays(respondWithinDays));
        await session.SaveAsync(request, cancellationToken);
        await caseStatus.MoveAsync(application, ApplicationStatus.InformationRequested, actor, "information requested", cancellationToken, new StatusExtras(
            NextAction: "Answer the destination's question",
            InformationRequest: new InformationRequestView(request.Id, request.Question, request.RespondBy)));
    }

    public async Task ApplicantRespondedAsync(ApplicantResponseV1 response, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.Query<DestinationApplication>().SingleOrDefaultAsync(a => a.HomeDraftId == response.DraftId, cancellationToken);
        if (application is null || application.Status != ApplicationStatus.InformationRequested)
        {
            return;
        }

        var request = await session.GetAsync<InformationRequest>(response.InformationRequestId, cancellationToken);
        if (request is null || request.ApplicationId != application.Id || request.Status != InformationRequestStatus.Open)
        {
            return;
        }

        request.Status = InformationRequestStatus.Answered;
        request.Response = response.Response.Length > 4000 ? response.Response[..4000] : response.Response;
        request.RespondedAt = timeProvider.GetUtcNow();
        await caseStatus.MoveAsync(application, ApplicationStatus.UnderReview, "applicant", "information provided", cancellationToken);
        await workflow.ReopenHumanTaskAsync(application, cancellationToken);
    }

    public async Task WithdrawAsync(WithdrawV1 withdraw, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.Query<DestinationApplication>().SingleOrDefaultAsync(a => a.HomeDraftId == withdraw.DraftId, cancellationToken);
        if (application is null || ApplicationLifecycle.IsFinal(application.Status))
        {
            return;
        }

        foreach (var task in await session.Query<ReviewTask>().Where(t => t.ApplicationId == application.Id && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed)).ToListAsync(cancellationToken))
        {
            task.Status = ReviewTaskStatus.Completed;
            task.CompletedAt = timeProvider.GetUtcNow();
        }

        var instance = await session.Query<WorkflowInstance>().SingleOrDefaultAsync(i => i.ApplicationId == application.Id, cancellationToken);
        if (instance is not null)
        {
            instance.Status = WorkflowStatus.Completed;
            await workflow.CancelWaitsAsync(application.Id, cancellationToken);
        }

        await caseStatus.MoveAsync(application, ApplicationStatus.Withdrawn, "applicant", withdraw.Reason, cancellationToken);
    }

    private async Task<ReviewTask> OpenTaskAsync(Guid applicationId, CancellationToken cancellationToken) =>
        await unitOfWork.Session.Query<ReviewTask>()
            .Where(t => t.ApplicationId == applicationId && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed))
            .FirstOrDefaultAsync(cancellationToken)
        ?? throw ServiceProblemException.Conflict("no-task", "this application has no open review task");

    private CaseSummary Summarise(DestinationApplication a, ReviewTask? task) =>
        new(a.Id, a.ApplicationNumber, caseStatus.ApplicantName(a), a.Nationality, a.ProductCode, a.ProductVersionNumber, a.Expedited, a.Status, a.ReceivedAt, task?.Id, task?.ClaimedBy, a.DecidedAt is null ? a.DecisionDueAt : null, a.Priority, task?.StepId, a.RiskLevel);
}
