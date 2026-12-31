using Vnti.Core.Services.Identity;
using System.Text.Json;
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

public sealed record CaseSummary(Guid Id, string ApplicationNumber, string ApplicantName, string Nationality, string ProductCode, int ProductVersion, bool Expedited, ApplicationStatus Status, DateTimeOffset ReceivedAt, Guid? OpenTaskId, string? ClaimedBy, DateTimeOffset? DecisionDueAt = null, bool Priority = false, string? OpenTaskStep = null, string? RiskLevel = null, Identity.StaffRef? Claimant = null,
    DateTimeOffset? ResubmittedAt = null, AuthorisationStatus? ApprovalStatus = null, string? PendingAction = null, string? Kind = null, bool FirstApprover = false, bool? Renewal = null,
    DateTimeOffset? DecisionWarnAt = null, DateTimeOffset? DecisionPausedAt = null);

/// <summary>A finding; <paramref name="Kind"/> and <paramref name="Subject"/> (evidence or check) let the portal name the rule in plain language (OP item 12).</summary>
public sealed record FindingView(int Round, AssessmentDimension Dimension, string RuleId, FindingOutcome Outcome, string Explanation, string? EvidenceRef, string? Kind = null, string? Subject = null);

public sealed record CheckView(string CheckKind, CheckStatus Status, string ResultCode, string Provider, string? Reference, DateTimeOffset CompletedAt, string? Detail);

public sealed record EventView(ApplicationStatus? From, ApplicationStatus To, string Actor, string? Reason, DateTimeOffset OccurredAt);

public sealed record StepLogView(string StepId, string StepType, string Outcome, string? Detail, DateTimeOffset OccurredAt);

/// <param name="Documents">O37: the documents asked for; the files are among the case attachments (code "rfi-N/request id").</param>
/// <param name="Answers">O37: the traveller's answers to the form asked for, with the field labels.</param>
public sealed record RequestView(Guid Id, string Question, InformationRequestStatus Status, DateTimeOffset RequestedAt, DateTimeOffset RespondBy, string? Response, DateTimeOffset? RespondedAt,
    IReadOnlyList<RequestedDocument>? Documents = null, string? FormName = null, IReadOnlyList<RequestAnswerView>? Answers = null);

/// <summary>O37: one answer to an information request's form, as the officer reads it.</summary>
public sealed record RequestAnswerView(string Field, string Label, string Value);

public sealed record DecisionView(DecisionOutcome Outcome, bool Automated, string DecidedBy, string ReasonCode, string? ReasonText, int ProductVersionNumber, DateTimeOffset DecidedAt, DecisionStage Stage, string? TravellerNote = null, string? NoteForCountries = null);

public sealed record PaymentView(decimal Amount, string Currency, PaymentStatus Status, DateTimeOffset? CompletedAt);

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
    bool RefusalReasonShown = true,
    IReadOnlyList<PreviousDecisionView>? PreviousDecisions = null,
    IReadOnlyDictionary<string, Identity.StaffRef>? Staff = null,
    IReadOnlyList<CasePhotoView>? Photos = null,
    IReadOnlyList<string>? OpenTaskSteps = null,
    bool Claimable = false,
    IReadOnlyList<AuthorisationStatusView>? AuthorisationHistory = null,
    IReadOnlyList<PreviousEmployer>? PreviousEmployers = null,
    Guid? WorkflowRunId = null,
    CaseClaimView? Claim = null,
    ApprovalActionsView? ApprovalActions = null,
    string? PreselectedGrantReason = null,
    bool TellsOtherCountries = false,
    EarlierApprovalView? EarlierApproval = null);

/// <summary>ADR-097: the approval of this country a renewal follows.</summary>
public sealed record EarlierApprovalView(Guid ApplicationId, string ApplicationNumber, string AuthorisationNumber, AuthorisationStatus Status, DateTimeOffset GrantedAt, DateTimeOffset ValidUntil);

/// <summary>ADR-090: one status change of the case's authorisation: who, when and why.</summary>
public sealed record AuthorisationStatusView(AuthorisationStatus Status, string Actor, string? Reason, DateTimeOffset OccurredAt);

/// <summary>ADR-090: an employer the traveller declared before and replaced; self-declared, like the current one.</summary>
public sealed record PreviousEmployer(EmployerV1 Employer, DateTimeOffset ReplacedAt);

/// <summary>ADR-076: a photo of the applicant received with the application or a trip, opened like a document (audited).</summary>
/// <param name="Kind">passport, live or trip.</param>
/// <param name="TripCheckId">For a trip selfie, the trip check it belongs to.</param>
public sealed record CasePhotoView(Guid Id, string Kind, Guid? TripCheckId, DateTimeOffset TakenAt);

/// <summary>ADR-059: an answer with the label it was asked with; Form names the applicant form the field came from.</summary>
public sealed record CaseAnswerView(string Id, string Label, string Value, string? Form);

/// <summary>ADR-049 decision 5: this country's risk level of the case and the criteria that matched; never sent to another country.</summary>
public sealed record CaseRiskView(string Level, int Likelihood, int Severity, IReadOnlyList<Vnti.Core.Services.Assessments.RiskMatch> Matched, DateTimeOffset AssessedAt, string? Matrix = null, Vnti.Core.Services.Assessments.RiskGrid? Grid = null);

/// <summary>
/// ADR-049: the case's part in a submission to several countries, as this country knows it. Stage is the internal
/// status: "firstApproval" when the other destinations wait for this decision, "destination" otherwise.
/// </summary>
public sealed record CaseSubmissionView(string Stage, string? FirstApprovalKind, IReadOnlyList<WaitingDestinationV1> WaitingDestinations, decimal? CollectedForOthers, string? PaidTo);

/// <summary>A document received with the application (ADR-040); the file itself is fetched one at a time, audited.</summary>
public sealed record CaseAttachmentView(Guid Id, string RequirementCode, string? Label, string FileName, string MediaType, int SizeBytes, string Sha256, DateTimeOffset ReceivedAt, bool Available);

/// <summary>What the run is waiting for (ADR-007): a timer, or an event that the country or the platform signals.</summary>
public sealed record WaitView(string StepId, WorkflowWaitKind Kind, string? EventName, DateTimeOffset? DueAt, DateTimeOffset CreatedAt);

/// <summary>Retention state of a case (FR-AUD-004): legal hold, and when its content was removed.</summary>
public sealed record CaseRetentionView(bool LegalHold, string? LegalHoldReason, DateTimeOffset? ContentRedactedAt);

/// <param name="ReasonCode">ADR-063 (walkthrough item 13): a code from the country's decision reason list for this outcome.</param>
/// <param name="ReasonText">The officer's internal note; it stays at the destination.</param>
/// <param name="TravellerNote">Optional free text the traveller reads with the reason, when the country allows it.</param>
/// <param name="NoteForCountries">ADR-095: with a home approval only, an optional note to the officers of the other countries; the traveller never sees it.</param>
public sealed record DecisionInput(DecisionOutcome Outcome, string ReasonCode, string? ReasonText, string? TravellerNote = null, string? NoteForCountries = null);

/// <summary>
/// Officer case work (FR-OFF, FR-DEC): queue, case view with per-dimension findings and provenance,
/// claim, decide, request information. Every case view is audited with its purpose.
/// </summary>
public sealed partial class SvcCaseReview(
    UnitOfWork unitOfWork,
    SvcAudit audit,
    SvcCaseStatus caseStatus,
    SvcWorkflowRuntime workflow,
    SvcAuthorisations authorisations,
    TimeProvider timeProvider,
    DocumentContent documents,
    Settings.CountrySettingsCache settings,
    SvcOwnHistory history,
    Identity.SvcStaffDirectory staff,
    Workflow.SvcCountryForms forms,
    Workflow.SvcCountryLookups lookups,
    CaseAccess access,
    Notifications.SvcStaffNotifications staffNotifications)
{
    public const int MaxRfiDays = 30;
    public const int MaxTravellerNote = 1000;

    public async Task<CaseDetail> GetAsync(Guid id, string actor, string role, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        var tasks = await CaseClaims.OpenTasksAsync(session, id, cancellationToken);
        var task = tasks.Count > 0 ? tasks[0] : null;
        var claimedBy = tasks.Select(t => t.ClaimedBy).FirstOrDefault(c => c is not null);
        var findings = await session.Query<AssessmentFinding>().Where(f => f.ApplicationId == id).OrderByDescending(f => f.Round).ThenBy(f => f.Dimension).ToListAsync(cancellationToken);
        var checks = await session.Query<ExternalCheck>().Where(c => c.ApplicationId == id).OrderBy(c => c.CompletedAt).ToListAsync(cancellationToken);
        var events = await session.Query<ApplicationEvent>().Where(e => e.ApplicationId == id).OrderBy(e => e.OccurredAt).ToListAsync(cancellationToken);
        var instance = await session.Query<WorkflowInstance>().SingleOrDefaultAsync(i => i.ApplicationId == id, cancellationToken);
        var log = instance is null ? [] : await session.Query<WorkflowStepLog>().Where(l => l.InstanceId == instance.Id).OrderBy(l => l.OccurredAt).ToListAsync(cancellationToken);
        var requests = await session.Query<InformationRequest>().Where(r => r.ApplicationId == id).OrderBy(r => r.RequestedAt).ToListAsync(cancellationToken);
        var decision = await session.Query<Decision>().Where(d => d.ApplicationId == id).OrderByDescending(d => d.DecidedAt).FirstOrDefaultAsync(cancellationToken);
        var payment = await session.Query<PaymentOrder>().SingleOrDefaultAsync(p => p.ApplicationId == id && p.EntryRightId == null, cancellationToken);
        var authorisation = await session.Query<Authorisation>().SingleOrDefaultAsync(a => a.ApplicationId == id, cancellationToken);

        var statusChanges = authorisation is null ? [] : await session.Query<AuthorisationStatusEvent>().Where(e => e.AuthorisationId == authorisation.Id).OrderBy(e => e.OccurredAt).ToListAsync(cancellationToken);
        var hits = await session.Query<ScreeningHit>().Where(h => h.ApplicationId == id).OrderBy(h => h.ObservedAt).ToListAsync(cancellationToken);
        var waits = await workflow.OpenWaitsAsync(id, cancellationToken);
        var countrySettings = (await settings.GetAsync(cancellationToken)).Body;
        if (tasks.Any(t => t.Status == ReviewTaskStatus.Claimed && t.ClaimedBy == actor))
        {
            await CaseClaims.TouchAsync(session, id, actor, timeProvider.GetUtcNow(), cancellationToken);
        }

        await audit.AppendAsync(session, new AuditEntry(actor, "application.viewed", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), TargetId: id.ToString(), Purpose: MessagePurposes.ApplicationProcessing), cancellationToken);

        // OP item 8: every staff member on the page by display name (email on hover), never the account id.
        var rules = await RulesAsync(application, cancellationToken);
        var names = await staff.NamesAsync(new[] { claimedBy, decision?.DecidedBy }.Concat(events.Select(e => e.Actor)).Concat(hits.Select(h => h.ResolvedBy)).Concat(requests.Select(r => r.RequestedBy)).Concat(statusChanges.Select(e => e.Actor)), cancellationToken);
        var photos = (await session.Query<CaseAttachment>().Where(a => a.ApplicationId == id && a.RequirementCode.StartsWith("face:") && (a.ContentProtected != null || a.ContentKey != null))
                .Select(a => new { a.Id, a.RequirementCode, a.ReceivedAt }).ToListAsync(cancellationToken))
            .OrderBy(p => p.ReceivedAt).Select(p => new CasePhotoView(p.Id, FacePhotos.KindOf(p.RequirementCode), FacePhotos.TripOf(p.RequirementCode), p.ReceivedAt)).ToList();
        return new CaseDetail(
            Summarise(application, task, claimedBy) with { Claimant = claimedBy is null ? null : names[claimedBy] },
            application.ContentRedactedAt is null ? caseStatus.ReadPackage(application) : null,
            findings.Select(f => new FindingView(f.Round, f.Dimension, f.RuleId, f.Outcome, f.Explanation, f.EvidenceRef, rules.GetValueOrDefault(f.RuleId)?.Kind, rules.GetValueOrDefault(f.RuleId) is { } r ? r.Evidence ?? r.Check : null)).ToList(),
            checks.Select(c => new CheckView(c.CheckKind, c.Status, c.ResultCode, c.Provider, c.ProviderReference, c.CompletedAt, c.Detail)).ToList(),
            events.Select(e => new EventView(e.FromStatus, e.ToStatus, e.Actor, e.Reason, e.OccurredAt)).ToList(),
            log.Select(l => new StepLogView(l.StepId, l.StepType, l.Outcome, l.Detail, l.OccurredAt)).ToList(),
            requests.Select(RequestViewOf).ToList(),
            decision is null ? null : new DecisionView(decision.Outcome, decision.Automated, decision.DecidedBy, decision.ReasonCode, decision.ReasonText, decision.ProductVersionNumber, decision.DecidedAt, decision.Stage, decision.TravellerNote, decision.NoteForCountries),
            payment is null ? null : new PaymentView(payment.Amount, payment.Currency, payment.Status, payment.CompletedAt),
            authorisation is null ? null : new AuthorisationView(authorisation.Id, authorisation.AuthorisationNumber, authorisation.ApplicationId, application.ApplicationNumber, authorisation.ProductCode, authorisation.Status, authorisation.ValidFrom, authorisation.ValidUntil, authorisation.IssuedAt, BorderSyncView.Of(authorisation), authorisation.FastTrack,
                StatusReasonCode: authorisation.StatusReasonCode, StatusNote: authorisation.StatusNote, SuspendedUntil: authorisation.SuspendedUntil),
            hits.Select(h => new ScreeningHitView(h.Id, h.Source, h.SourceKind, h.ListVersion, h.MatchType, h.Confidence, h.MatchAttributes, h.ObservedAt, h.Status, h.ResolvedBy, h.Resolution, h.ResolvedAt, h.MatchedName)).ToList(),
            new CaseRetentionView(application.LegalHold, application.LegalHoldReason, application.ContentRedactedAt),
            waits.Select(w => new WaitView(w.StepId, w.Kind, w.EventName, w.DueAt, w.CreatedAt)).ToList(),
            application.ContentRedactedAt is null ? await workflow.AllowedOutcomesAsync(application, cancellationToken) : null,
            task?.DueAt,
            await AttachmentsAsync(application, cancellationToken),
            application.RiskLevel is null ? null : new CaseRiskView(application.RiskLevel, application.RiskLikelihood ?? 1, application.RiskSeverity ?? 1,
                application.RiskJson is null ? [] : System.Text.Json.JsonSerializer.Deserialize<List<Vnti.Core.Services.Assessments.RiskMatch>>(application.RiskJson, RiskJson) ?? [], application.RiskAssessedAt ?? application.ReceivedAt, application.RiskMatrix,
                application.RiskGridJson is null ? null : System.Text.Json.JsonSerializer.Deserialize<Vnti.Core.Services.Assessments.RiskGrid>(application.RiskGridJson, RiskJson)),
            SubmissionOf(application, application.ContentRedactedAt is null ? caseStatus.ReadPackage(application) : null),
            application.ContentRedactedAt is null ? await AnswersAsync(application, caseStatus.ReadPackage(application), cancellationToken) : null,
            // ADR-063 (walkthrough item 13): the reasons the officer picks from and whether a note to the traveller is allowed.
            (countrySettings.CaseHandling ?? new Settings.CaseHandlingSettings()).Reasons,
            (countrySettings.Applications ?? new Settings.ApplicationPreferences()).TravellerNoteFreeText,
            (countrySettings.Applications ?? new Settings.ApplicationPreferences()).ShowRefusalReason,
            // ADR-063 (walkthrough item 5): this country's own earlier decisions on the person.
            await history.ForAsync(application, cancellationToken),
            names,
            photos,
            tasks.Select(t => t.StepId).Where(s => s != CaseClaims.ControlStep).ToList(),
            // ADR-085: every action needs the claim; the page offers it only when this person can take it.
            !tasks.Any(t => t.Status == ReviewTaskStatus.Claimed)
                && (tasks.Count > 0 ? await MayTakeAnyAsync(tasks, actor, role, cancellationToken) : instance is not null && await MayControlAsync(application, cancellationToken)),
            statusChanges.Select(e => new AuthorisationStatusView(e.Status, e.Actor, e.Reason, e.OccurredAt)).ToList(),
            caseStatus.PreviousEmployers(application),
            instance?.Id,
            await ClaimViewAsync(application, tasks, actor, role, cancellationToken),
            authorisation is null ? null : await authorisations.ActionsAsync(authorisation, application.Nationality, actor, cancellationToken),
            GrantReasons.Preselected(countrySettings.CaseHandling ?? new Settings.CaseHandlingSettings(), checks, findings, hits),
            await TellsOtherCountriesAsync(application, cancellationToken),
            application.ContentRedactedAt is null ? await EarlierApprovalAsync(application, caseStatus.ReadPackage(application).RenewsApplicationNumber, cancellationToken) : null);
    }

    /// <summary>The approval that <paramref name="number"/> led to, when it is of the same person.</summary>
    private async Task<EarlierApprovalView?> EarlierApprovalAsync(DestinationApplication application, string? number, CancellationToken cancellationToken)
    {
        if (number is null)
        {
            return null;
        }

        var session = unitOfWork.Session;
        var earlier = await session.Query<DestinationApplication>().Where(a => a.ApplicationNumber == number && a.SubjectId == application.SubjectId && a.HomeDeployment == application.HomeDeployment).Select(a => new { a.Id }).SingleOrDefaultAsync(cancellationToken);
        var approval = earlier is null ? null : await session.Query<Authorisation>().SingleOrDefaultAsync(a => a.ApplicationId == earlier.Id, cancellationToken);
        return approval is null ? null : new EarlierApprovalView(approval.ApplicationId, number, approval.AuthorisationNumber, approval.Status, approval.IssuedAt, approval.ValidUntil);
    }

    /// <summary>OP item 12: the pinned version's rules by id, so findings can be named in plain language. An unreadable definition gives none.</summary>
    private async Task<IReadOnlyDictionary<string, RuleDefinition>> RulesAsync(DestinationApplication application, CancellationToken cancellationToken)
    {
        var version = await unitOfWork.Session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
        try
        {
            return version is null ? new Dictionary<string, RuleDefinition>() : ProductDefinition.Parse(version.DefinitionJson).Rules
                .GroupBy(r => r.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        }
        catch (System.Text.Json.JsonException)
        {
            return new Dictionary<string, RuleDefinition>();
        }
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
            application.MemberShare, prepaid?.Collector);
    }

    private async Task<IReadOnlyList<CaseAttachmentView>> AttachmentsAsync(DestinationApplication application, CancellationToken cancellationToken)
    {
        var rows = await unitOfWork.Session.Query<CaseAttachment>().Where(a => a.ApplicationId == application.Id && !a.RequirementCode.StartsWith("face:")).OrderBy(a => a.RequirementCode).ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return [];
        }

        var product = await unitOfWork.Session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
        var requirements = product is null ? [] : ProductDefinition.Parse(product.DefinitionJson).Attachments ?? [];
        // O37: a document sent with an answer to an information request is labelled with the name the request gave it.
        var asked = new Dictionary<string, string>(StringComparer.Ordinal);
        if (rows.Any(a => a.RequirementCode.StartsWith("rfi-", StringComparison.Ordinal)))
        {
            foreach (var request in await unitOfWork.Session.Query<InformationRequest>().Where(r => r.ApplicationId == application.Id && r.DocumentsJson != null).ToListAsync(cancellationToken))
            {
                var named = InformationRequests.Documents(request) ?? [];
                for (var i = 0; i < named.Count; i++)
                {
                    asked[$"{InformationReplies.DocumentCode(i)}/{request.Id:N}"] = named[i].Name;
                }
            }
        }

        return rows.Select(a => new CaseAttachmentView(a.Id, a.RequirementCode, asked.GetValueOrDefault(a.RequirementCode) ?? requirements.FirstOrDefault(r => r.Code == a.RequirementCode)?.Label.For(null), a.FileName, a.MediaType, a.SizeBytes, a.Sha256, a.ReceivedAt, DocumentContent.Has(a))).ToList();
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

    /// <summary>
    /// ADR-098: the small picture of a document on the case page, or null when none can be made of it. It is part of
    /// showing the case, so it is not logged as opening the document.
    /// </summary>
    public async Task<byte[]?> AttachmentPictureAsync(Guid applicationId, Guid attachmentId, CancellationToken cancellationToken)
    {
        var attachment = await unitOfWork.Session.GetAsync<CaseAttachment>(attachmentId, cancellationToken);
        if (attachment is null || attachment.ApplicationId != applicationId)
        {
            throw ServiceProblemException.NotFound("attachment");
        }

        if (attachment.PictureProtected is { } made)
        {
            return Convert.FromBase64String(caseStatus.Protector.Unprotect(made));
        }

        if (attachment.PictureMadeAt is not null || await documents.GetAsync(attachment, cancellationToken) is not { } stored)
        {
            return null;
        }

        var picture = await FilePictures.MakeAsync(Convert.FromBase64String(caseStatus.Protector.Unprotect(stored)), attachment.MediaType, cancellationToken);
        attachment.PictureProtected = picture is null ? null : caseStatus.Protector.Protect(Convert.ToBase64String(picture));
        attachment.PictureMadeAt = timeProvider.GetUtcNow();
        return picture;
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

        var countriesNote = input.Outcome != DecisionOutcome.Grant || string.IsNullOrWhiteSpace(input.NoteForCountries) ? null : input.NoteForCountries.Trim();
        if (countriesNote is { Length: > MaxTravellerNote })
        {
            throw ServiceProblemException.Invalid("countries-note-too-long", $"the note for other countries is at most {MaxTravellerNote} characters");
        }

        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(applicationId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        if (countriesNote is not null && !(await TellsOtherCountriesAsync(application, cancellationToken)))
        {
            throw ServiceProblemException.Invalid("countries-note-not-allowed", "only a home approval carries a note for other countries, when this country shares its assessment");
        }

        var reconsideration = application.Status == ApplicationStatus.UnderReconsideration;
        if (application.Status != ApplicationStatus.UnderReview && !reconsideration && !(application.Status == ApplicationStatus.InformationRequested && input.Outcome == DecisionOutcome.Refuse))
        {
            throw ServiceProblemException.Conflict("not-reviewable", $"an application in {application.Status} cannot be decided");
        }

        if (!reconsideration)
        {
            await workflow.RequireOutcomeAsync(application, input.Outcome == DecisionOutcome.Grant ? HumanOutcomes.Grant : HumanOutcomes.Refuse, cancellationToken);
        }

        // OP item 6, ADR-085: the case must be claimed by the person deciding.
        var task = await CaseClaims.RequireAsync(session, applicationId, actor, timeProvider.GetUtcNow(), cancellationToken, decision: true);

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
        await CaseClaims.CompleteStepAsync(session, applicationId, task.StepId, now, cancellationToken);
        var stage = reconsideration ? DecisionStage.Reconsideration : DecisionStage.Initial;
        var decision = Decision.Create(Guid.CreateVersion7(), applicationId, input.Outcome, automated: false, actor, input.ReasonCode, input.ReasonText, application.ProductVersionNumber, now, stage);
        decision.TravellerNote = travellerNote;
        decision.NoteForCountries = countriesNote;
        await session.SaveAsync(decision, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "application.decided", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), TargetId: applicationId.ToString(), Reason: $"{stage} {input.Outcome}: {input.ReasonCode}"), cancellationToken);
        if (!reconsideration)
        {
            await workflow.CompleteHumanTaskAsync(applicationId, input.Outcome.ToString().ToLowerInvariant(), cancellationToken);
        }

        if (input.Outcome == DecisionOutcome.Grant)
        {
            var product = await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
            await authorisations.GrantAsync(application, ProductDefinition.Parse(product.DefinitionJson), caseStatus.ReadPackage(application), actor, input.ReasonCode, cancellationToken, travellerNote, countriesNote);
            return;
        }

        // The traveller sees the reason's label, where this country shows it (ADR-089), and any note to them; the officer's
        // internal note stays in the node.
        var shown = (countrySettings.Applications ?? new Settings.ApplicationPreferences()).ShowRefusalReason;
        var refusedProduct = await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
        var days = ProductDefinition.Parse(refusedProduct.DefinitionJson).ReconsiderationDays;
        await caseStatus.MoveAsync(application, ApplicationStatus.Refused, actor, input.ReasonCode, cancellationToken, new StatusExtras(
            NextAction: reconsideration
                ? "The destination confirmed the refusal on reconsideration. The decision letter states any further appeal route."
                : days is null
                    ? "The destination refused this application. The decision letter states how to seek review."
                    : $"The destination refused this application. You may ask for reconsideration within {days} days.",
            ReasonCode: shown ? input.ReasonCode : null,
            ReasonLabel: shown ? reason.Label : null,
            TravellerNote: travellerNote));
    }

    /// <summary>ADR-095: whether an approval of this case tells the other countries this country's risk level (and an optional note).</summary>
    private async Task<bool> TellsOtherCountriesAsync(DestinationApplication application, CancellationToken cancellationToken) =>
        ((await settings.GetAsync(cancellationToken)).Body.Applications ?? new Settings.ApplicationPreferences()).SendRiskLevel
        && await unitOfWork.Session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken) is { } product
        && ProductDefinition.Parse(product.DefinitionJson).Kind == ProductKinds.HomeApproval;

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
        await CaseClaims.OpenAsync(session, ReviewTask.Create(Guid.CreateVersion7(), application.Id, instance.Id, "reconsideration", Core.Services.Security.Roles.Supervisor, now), now, cancellationToken);
        await caseStatus.MoveAsync(application, ApplicationStatus.UnderReconsideration, "applicant", Truncate(request.Grounds, 4000), cancellationToken, new StatusExtras(
            NextAction: "A supervisor who was not part of the first decision is reconsidering your application."));
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];

    /// <summary>The documents an officer can ask for, with their labels.</summary>
    public async Task<IReadOnlyList<LookupOption>> RequestableDocumentsAsync(CancellationToken cancellationToken) =>
        InformationDocuments.Choices((await lookups.ActiveAsync(cancellationToken)).GetValueOrDefault(InformationDocuments.LookupCode));

    public async Task RequestInformationAsync(Guid applicationId, string question, int respondWithinDays, IReadOnlyList<RequestedDocument>? documentsAsked, string? formCode, string actor, CancellationToken cancellationToken)
    {
        // ADR-071: the officer chooses the documents to upload (each required or optional) and may add a form. Ahmad 23
        // December 2026: they come from the country's lookup, plus the additional documents the note describes.
        string? unknown = null;
        var asked = documentsAsked is { Count: > 0 } ? InformationDocuments.Resolve(documentsAsked, await RequestableDocumentsAsync(cancellationToken), Workflow.SvcCountryLookups.DefaultLanguage, out unknown) : null;
        if (unknown is not null)
        {
            throw ServiceProblemException.Invalid("documents", unknown);
        }

        if (new InformationStepConfig("documents", Documents: asked).Problems().FirstOrDefault() is { } documentProblem)
        {
            throw ServiceProblemException.Invalid("documents", documentProblem);
        }

        if (string.IsNullOrWhiteSpace(question) || question.Length > 2000)
        {
            throw ServiceProblemException.Invalid("question", "write a note of up to 2000 characters saying what you need");
        }

        if (respondWithinDays is < 1 or > MaxRfiDays)
        {
            throw ServiceProblemException.Invalid("respond-within", $"respond within 1 to {MaxRfiDays} days");
        }

        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(applicationId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        await workflow.RequireOutcomeAsync(application, HumanOutcomes.RequestInformation, cancellationToken);
        await OpenTaskAsync(applicationId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var task = await CaseClaims.RequireAsync(session, applicationId, actor, now, cancellationToken, decision: true);
        await CaseClaims.CompleteStepAsync(session, applicationId, task.StepId, now, cancellationToken);
        var request = InformationRequest.Create(Guid.CreateVersion7(), applicationId, question, actor, now, now.AddDays(respondWithinDays));
        request.DocumentsJson = asked is null ? null : JsonSerializer.Serialize(asked, ProductDefinition.JsonOptions);
        if (!string.IsNullOrWhiteSpace(formCode))
        {
            var version = await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken) ?? throw ServiceProblemException.NotFound("service version");
            var form = await forms.InformationFormAsync(formCode, ProductDefinition.Parse(version.DefinitionJson), cancellationToken)
                ?? throw ServiceProblemException.Invalid("form", $"form '{formCode}' is not in Workflow > Forms");
            request.FormJson = JsonSerializer.Serialize(form, ProductDefinition.JsonOptions);
        }

        await session.SaveAsync(request, cancellationToken);
        await caseStatus.MoveAsync(application, ApplicationStatus.InformationRequested, actor, "information requested", cancellationToken, new StatusExtras(
            NextAction: "Answer the destination's question",
            InformationRequest: InformationRequests.View(request)));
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

        // O37: the home service checked the answer; it is checked again here, and an answer that does not meet the
        // request is kept for the officer with what is missing rather than lost.
        var now = timeProvider.GetUtcNow();
        var view = InformationRequests.View(request);
        var formAnswers = InformationReplies.FormAnswers(view.Form, response.Answers);
        var files = (response.Attachments ?? []).Where(f => f.ContentBase64 is not null).ToList();
        var problems = InformationReplies.Problems(view, response.Response, formAnswers, files.Select(f => f.Code).ToList());
        request.Status = InformationRequestStatus.Answered;
        request.Response = response.Response.Length > InformationReplies.MaxResponseLength ? response.Response[..InformationReplies.MaxResponseLength] : response.Response;
        request.RespondedAt = now;
        request.AnswersJson = formAnswers.Count == 0 ? null : JsonSerializer.Serialize(formAnswers, ProductDefinition.JsonOptions);
        foreach (var file in files.Where(f => (view.Documents?.Count ?? 0) > 0 && f.Code.StartsWith("rfi-", StringComparison.Ordinal)))
        {
            var attachment = CaseAttachment.Create(Guid.CreateVersion7(), application.Id, $"{file.Code}/{request.Id:N}", file.FileName, file.MediaType, file.SizeBytes, file.Sha256, now);
            await documents.SetAsync(attachment, DocumentContent.CaseAttachments, caseStatus.Protector.Protect(file.ContentBase64!), cancellationToken);
            await session.SaveAsync(attachment, cancellationToken);
        }

        await audit.AppendAsync(session, new AuditEntry("applicant", "information.answered", problems.Count == 0 ? AuditOutcomes.Succeeded : AuditOutcomes.Failed, application.CountryCode,
            TargetType: nameof(InformationRequest), TargetId: request.Id.ToString(),
            Reason: problems.Count == 0 ? $"{files.Count} document(s), {formAnswers.Count} form answer(s)" : string.Join("; ", problems)), cancellationToken);
        // ADR-092: "Resubmitted" until this country decides or asks again; the officer who asked hears of it.
        application.ResubmittedAt = now;
        await staffNotifications.TellAsync(application, request.RequestedBy, "information-answered", $"The traveller answered your question on {application.ApplicationNumber}", cancellationToken);
        if (await workflow.WaitsForInformationAsync(application.Id, cancellationToken))
        {
            // OP item 28: the run asked (a Document or Additional information activity); it continues from there.
            await workflow.SignalAsync(application.Id, SystemEvents.InformationProvided, "applicant", system: true, cancellationToken);
            return;
        }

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

        if (withdraw is { Discarded: true, Replaced: false } && await session.Query<PaymentOrder>().AnyAsync(o => o.ApplicationId == application.Id && o.EntryRightId == null && o.Status == PaymentStatus.Paid, cancellationToken))
        {
            // ADR-084: the payment came before the discard. The case goes on; the traveller's service decides whether it stays.
            await caseStatus.NotifyHomeAsync(application, new StatusExtras(PaidAfterDiscard: true), cancellationToken);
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

        application.Discarded = withdraw.Discarded;
        await caseStatus.MoveAsync(application, ApplicationStatus.Withdrawn, "applicant", withdraw.Reason, cancellationToken);
    }

    private async Task<ReviewTask> OpenTaskAsync(Guid applicationId, CancellationToken cancellationToken) =>
        await CaseClaims.OpenTasksAsync(unitOfWork.Session, applicationId, cancellationToken) is { Count: > 0 } open ? open[0]
        : throw ServiceProblemException.Conflict("no-task", "this application has no open review task");

    private CaseSummary Summarise(DestinationApplication a, ReviewTask? task, string? claimedBy) =>
        new(a.Id, a.ApplicationNumber, caseStatus.ApplicantName(a), a.Nationality, a.ProductCode, a.ProductVersionNumber, a.Expedited, a.Status, a.ReceivedAt, task?.Id, claimedBy, a.DecidedAt is null ? a.DecisionDueAt : null, a.Priority, task?.StepId, a.RiskLevel,
            ResubmittedAt: ShownStatuses.Answered.Contains(a.Status) ? a.ResubmittedAt : null, Kind: access.KindOf(a.Nationality), FirstApprover: a.FirstApprover == true && !access.IsCitizen(a.Nationality), Renewal: a.Renewal,
            DecisionWarnAt: a.DecidedAt is null ? a.DecisionWarnAt : null, DecisionPausedAt: a.DecidedAt is null ? a.DecisionPausedAt : null);

    /// <summary>O37: an information request as the officer reads it, with the documents asked for and the labelled form answers.</summary>
    private static RequestView RequestViewOf(InformationRequest r)
    {
        var form = InformationRequests.Form(r);
        var answers = InformationRequests.Answers(r);
        var labelled = form is not null && answers is { Count: > 0 } ? InformationReplies.Labelled(form, answers).Select(a => new RequestAnswerView(a.Field, a.Label, a.Value)).ToList() : null;

        return new RequestView(r.Id, r.Question, r.Status, r.RequestedAt, r.RespondBy, r.Response, r.RespondedAt, InformationRequests.Documents(r), form?.Name?.For(form.DefaultLanguage) ?? form?.Code, labelled);
    }
}
