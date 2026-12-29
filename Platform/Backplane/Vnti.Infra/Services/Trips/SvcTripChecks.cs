using Vnti.Core.Services.Identity;
using Vnti.Infra.Storage;
using NHibernate;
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
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Trips;

public sealed record TripCheckView(Guid Id, string Mode, string? Carrier, string? ServiceNumber, DateOnly ArrivalDate, string Status, IReadOnlyList<string> Reasons, DateTimeOffset RequestedAt, DateTimeOffset? CompletedAt,
    DateTimeOffset? DepartureAt = null, string? Purpose = null, int? StayDays = null, bool IdentityRechecked = false, string? DecidedBy = null);

/// <summary>
/// The destination's pre-travel check of a declared trip (ADR-041). First the node's own record: the authorisation is
/// active and valid on the arrival date and entries are left. Then, when the product's workflow has a trip entry, the
/// application's run is reopened there and follows the trip path; the answer is given when the run reaches its end.
/// One check runs at a time per application; later ones queue. A check is never charged. ADR-063 (walkthrough item 14):
/// the trip carries the purpose, stay, departure and identity re-check the traveller gave when asking for clearance; a stay
/// longer than the product allows is a record problem; a workflow with auto-clear off holds a clean trip for an officer.
/// A trip nobody answers in time is not refused: the traveller is processed at the border as usual.
/// </summary>
public sealed class SvcTripChecks(UnitOfWork unitOfWork, SvcAudit audit, NodeSettings node, TimeProvider timeProvider, SvcCaseStatus caseStatus, DocumentContent documents)
{
    public const string Actor = "trip-check";

    /// <summary>How long consultIssuer waits for the traveller's home service before answering unavailable.</summary>
    public static readonly TimeSpan IssuerTimeout = TimeSpan.FromMinutes(30);

    private static readonly string[] Passing = [ActivityResults.Passed, ActivityResults.Skipped, ActivityResults.Requested, CheckResultCodes.Clear];

    public async Task ReceiveAsync(string sender, TripDeclaredV1 trip, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.Query<DestinationApplication>().SingleOrDefaultAsync(a => a.HomeDraftId == trip.DraftId, cancellationToken)
            ?? throw new InvalidOperationException($"No application for draft {trip.DraftId}.");
        if (application.HomeDeployment != sender)
        {
            throw new InvalidOperationException($"{sender} is not the home service of this application.");
        }

        if (await session.Query<TripCheck>().AnyAsync(c => c.ApplicationId == application.Id && c.HomeTripId == trip.TripId, cancellationToken))
        {
            return;
        }

        var mode = WorkflowFacts.TripModes.Contains(trip.Mode) ? trip.Mode : "air";
        var check = TripCheck.Create(Guid.CreateVersion7(), application.Id, trip.TripId, mode, Trim(trip.Carrier, 40), Trim(trip.ServiceNumber, 12), trip.ArrivalDate, timeProvider.GetUtcNow());
        check.DepartureAt = trip.DepartureAt;
        check.Purpose = Trim(trip.Purpose, 40);
        check.StayDays = trip.StayDays is >= 1 and <= 365 ? trip.StayDays : null;
        check.IdentityRechecked = trip.IdentityRechecked;
        await session.SaveAsync(check, cancellationToken);
        // ADR-076: the selfie of the traveller's identity re-check, kept with the case like its other documents.
        if (application.ContentRedactedAt is null && FacePhotos.Accept(trip.Photo, FacePhotos.Trip(trip.TripId)) is not null)
        {
            var photo = CaseAttachment.Create(Guid.CreateVersion7(), application.Id, FacePhotos.Trip(check.Id), trip.Photo!.FileName, trip.Photo.MediaType, trip.Photo.SizeBytes, trip.Photo.Sha256, timeProvider.GetUtcNow());
            await documents.SetAsync(photo, DocumentContent.CaseAttachments, caseStatus.Protector.Protect(trip.Photo.ContentBase64!), cancellationToken);
            await session.SaveAsync(photo, cancellationToken);
        }

        await audit.AppendAsync(session, new AuditEntry(Actor, "trip.received", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(TripCheck), TargetId: check.Id.ToString(), Purpose: MessagePurposes.PreTravelCheck, CorrelationId: trip.DraftId.ToString()), cancellationToken);

        var reasons = await RecordProblemsAsync(application, check.ArrivalDate, cancellationToken, check.StayDays);
        if (reasons.Count > 0)
        {
            await FinishAsync(application, check, reasons, cancellationToken);
            return;
        }

        if (!await session.Query<TripCheck>().AnyAsync(c => c.ApplicationId == application.Id && c.Status == TripCheckStatus.Running, cancellationToken))
        {
            await StartAsync(application, check, cancellationToken);
        }
    }

    /// <summary>
    /// ADR-041 decision 2: the destination's own record. Anything short of an active authorisation that is valid on
    /// the arrival date, with entries left, answers "action needed" at once.
    /// </summary>
    public async Task<IReadOnlyList<string>> RecordProblemsAsync(DestinationApplication application, DateOnly arrival, CancellationToken cancellationToken, int? stayDays = null)
    {
        var session = unitOfWork.Session;
        var authorisations = await session.Query<Authorisation>().Where(a => a.ApplicationId == application.Id).OrderByDescending(a => a.IssuedAt).ToListAsync(cancellationToken);
        var current = authorisations.FirstOrDefault(a => a.Status == AuthorisationStatus.Active);
        if (current is null)
        {
            return [authorisations.Any(a => a.Status == AuthorisationStatus.RequiresRelink) ? TripChecks.RequiresRelink : TripChecks.NotAuthorised];
        }

        var reasons = new List<string>();
        var arrivalStart = new DateTimeOffset(arrival.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        if (current.ValidFrom > arrivalStart.AddDays(1))
        {
            reasons.Add(TripChecks.NotYetValid);
        }

        if (current.ValidUntil < arrivalStart)
        {
            reasons.Add(TripChecks.ExpiresBeforeArrival);
        }

        if (current.MaxEntries is { } max && current.VisaEffect)
        {
            var used = await session.Query<MovementEvent>().CountAsync(e => e.AuthorisationId == current.Id && e.Direction == MovementDirection.Entry && e.State == MovementState.Active, cancellationToken);
            if (used >= max)
            {
                reasons.Add(TripChecks.EntriesUsed);
            }
        }

        // ADR-063: the stay the traveller declared against the longest stay the product allows.
        if (stayDays is { } stay && await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken) is { } product
            && ProductDefinition.Parse(product.DefinitionJson).MaxStayDays is var longest and > 0 && stay > longest)
        {
            reasons.Add(TripChecks.StayTooLong);
        }

        return reasons;
    }

    /// <summary>Reopens the application's finished run at the trip entry, or answers from the record check alone.</summary>
    private async Task StartAsync(DestinationApplication application, TripCheck check, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var instance = await session.Query<WorkflowInstance>().SingleOrDefaultAsync(i => i.ApplicationId == application.Id, cancellationToken);
        if (instance is not null)
        {
            await session.LockAsync(instance, LockMode.Upgrade, cancellationToken);
        }

        var product = instance is null ? null : await session.GetAsync<ProductVersion>(instance.ProductVersionId, cancellationToken);
        var entry = product is null ? null : ProductDefinition.Parse(product.DefinitionJson).Workflow.TripEntry;
        if (instance is null || entry is null)
        {
            await FinishAsync(application, check, [], cancellationToken);
            return;
        }

        if (instance.Status == WorkflowStatus.Failed)
        {
            await FinishAsync(application, check, [TripChecks.CheckUnavailable], cancellationToken);
            return;
        }

        if (instance.Status != WorkflowStatus.Completed)
        {
            // The application's own run (card issuance, for instance) has not ended; the check waits for it.
            return;
        }

        check.Status = TripCheckStatus.Running;
        check.StartedAt = now;
        instance.TripCheckId = check.Id;
        instance.CurrentStepId = entry;
        instance.Status = WorkflowStatus.Running;
        instance.UpdatedAt = now;
        var days = check.ArrivalDate.DayNumber - DateOnly.FromDateTime(now.UtcDateTime).DayNumber;
        var right = await session.Query<EntryRight>()
            .Where(r => r.ApplicationId == application.Id && r.Status == EntryRightStatuses.Issued)
            .OrderByDescending(r => r.IssuedAt).FirstOrDefaultAsync(cancellationToken);
        var entriesLeft = right is null ? 0 : right.EntriesAllowed is { } allowed ? Math.Max(0, allowed - right.EntriesUsed) : WorkflowFacts.UnlimitedEntries;
        Workflow.SvcWorkflowFacts.Save(instance, new Dictionary<string, string>
        {
            [WorkflowFacts.TripEntryRightType] = right?.TypeCode ?? string.Empty,
            [WorkflowFacts.TripEntriesLeft] = entriesLeft.ToString(System.Globalization.CultureInfo.InvariantCulture),
            [WorkflowFacts.TripEvisaReference] = right?.EvisaReference ?? string.Empty,
            [WorkflowFacts.TripMode] = check.Mode,
            [WorkflowFacts.TripDaysToArrival] = days.ToString(System.Globalization.CultureInfo.InvariantCulture),
            [WorkflowFacts.TripPurpose] = check.Purpose ?? string.Empty,
            [WorkflowFacts.TripStayDays] = (check.StayDays ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture),
            [WorkflowFacts.TripIdentityRechecked] = check.IdentityRechecked ? "true" : "false",
        });
        await session.SaveAsync(WorkflowStepLog.Create(Guid.CreateVersion7(), instance.Id, entry, "tripEntry", "reopened", $"trip by {check.Mode} arriving {check.ArrivalDate:yyyy-MM-dd}", now), cancellationToken);
        await session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.WorkflowAdvance, MessagePurposes.ApplicationProcessing, application.HomeDraftId.ToString(), new WorkflowAdvanceV1(application.Id), now, cancellationToken);
    }

    /// <summary>
    /// The trip path reached its end (or failed): clear when every activity that ran on the path passed and the
    /// assessment round it made is all Satisfied. The run is closed again and the next queued trip starts.
    /// </summary>
    public async Task CompleteRunAsync(DestinationApplication application, WorkflowInstance instance, bool failed, CancellationToken cancellationToken)
    {
        if (instance.TripCheckId is not { } checkId)
        {
            return;
        }

        var session = unitOfWork.Session;
        var check = await session.GetAsync<TripCheck>(checkId, LockMode.Upgrade, cancellationToken);
        instance.TripCheckId = null;
        Workflow.SvcWorkflowFacts.Remove(instance, "trip.");
        instance.Status = WorkflowStatus.Completed;
        var since = check.StartedAt ?? check.RequestedAt;
        var reasons = new List<string>();
        if (failed)
        {
            reasons.Add(TripChecks.CheckUnavailable);
        }

        // ADR-041: the trip path re-validates; it flags what got worse since the grant. A result the officer already
        // weighed when granting (a possible match they cleared, a finding they reviewed) does not block the trip again.
        var checks = await session.Query<ExternalCheck>().Where(c => c.ApplicationId == application.Id).ToListAsync(cancellationToken);
        foreach (var latest in checks.Where(c => c.CompletedAt >= since).GroupBy(c => c.CheckKind).Select(g => g.OrderByDescending(c => c.CompletedAt).First()))
        {
            if (latest.CheckKind == WorkflowActivities.ConsultIssuer)
            {
                reasons.Add(latest.ResultCode switch
                {
                    ActivityResults.Passed => string.Empty,
                    ActivityResults.Failed => TripChecks.IssuerFailed,
                    ActivityResults.Review => TripChecks.IssuerReview,
                    _ => TripChecks.IssuerUnavailable,
                });
                continue;
            }

            var before = checks.Where(c => c.CheckKind == latest.CheckKind && c.CompletedAt < since).MaxBy(c => c.CompletedAt);
            var passes = latest.Status == CheckStatus.Completed && Passing.Contains(latest.ResultCode);
            var unchanged = before is not null && before.Status == latest.Status && before.ResultCode == latest.ResultCode;
            if (!passes && !unchanged)
            {
                reasons.Add(latest.Status == CheckStatus.Completed ? TripChecks.CheckNotPassed : TripChecks.CheckUnavailable);
            }
        }

        var findings = await session.Query<AssessmentFinding>().Where(f => f.ApplicationId == application.Id).Select(f => new { f.Round, f.Dimension, f.Outcome, f.CreatedAt }).ToListAsync(cancellationToken);
        var tripRound = findings.Where(f => f.CreatedAt >= since).Select(f => (int?)f.Round).Max();
        if (tripRound is not null)
        {
            var baseRound = findings.Where(f => f.CreatedAt < since).Select(f => (int?)f.Round).Max();
            int Rank(FindingOutcome o) => o switch { FindingOutcome.NotSatisfied => 3, FindingOutcome.ReviewRequired => 2, FindingOutcome.Unknown => 1, _ => 0 };
            int Worst(int? round, string dimension) => findings.Where(f => f.Round == round && f.Dimension.ToString() == dimension).Select(f => Rank(f.Outcome)).DefaultIfEmpty(0).Max();
            if (findings.Where(f => f.Round == tripRound).Select(f => f.Dimension.ToString()).Distinct().Any(d => Worst(tripRound, d) > (baseRound is null ? 0 : Worst(baseRound, d))))
            {
                reasons.Add(TripChecks.AssessmentNotSatisfied);
            }
        }

        // The record may have changed while the path ran (revocation, an entry recorded).
        reasons.AddRange(await RecordProblemsAsync(application, check.ArrivalDate, cancellationToken, check.StayDays));
        await FinishAsync(application, check, reasons.Where(r => r.Length > 0).Distinct(StringComparer.Ordinal).ToList(), cancellationToken);

        var next = await session.Query<TripCheck>().Where(c => c.ApplicationId == application.Id && c.Status == TripCheckStatus.Queued).OrderBy(c => c.RequestedAt).FirstOrDefaultAsync(cancellationToken);
        if (next is not null)
        {
            await StartAsync(application, next, cancellationToken);
        }
    }

    /// <summary>The application's own run ended: a trip that queued behind it starts now.</summary>
    public async Task StartQueuedAsync(DestinationApplication application, CancellationToken cancellationToken)
    {
        var next = await unitOfWork.Session.Query<TripCheck>().Where(c => c.ApplicationId == application.Id && c.Status == TripCheckStatus.Queued).OrderBy(c => c.RequestedAt).FirstOrDefaultAsync(cancellationToken);
        if (next is not null)
        {
            await StartAsync(application, next, cancellationToken);
        }
    }

    /// <summary>
    /// ADR-041 decision 4: asks the issuer of the traveller's record. Returns false, with the result recorded as
    /// unavailable, when no instrument allows the call; the run then continues without waiting.
    /// </summary>
    public async Task<bool> ConsultIssuerAsync(DestinationApplication application, WorkflowInstance instance, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var home = Deployments.CountryOf(application.HomeDeployment);
        if (!string.Equals(home, node.CountryValue, StringComparison.OrdinalIgnoreCase) && !node.LegalBasis.HasTripReconfirmationWith(home))
        {
            await session.SaveAsync(ExternalCheck.Create(Guid.CreateVersion7(), application.Id, WorkflowActivities.ConsultIssuer, CheckStatus.Unavailable, "node", null, "unavailable", $"no trip reconfirmation instrument with {home}", now), cancellationToken);
            return false;
        }

        var check = instance.TripCheckId is { } id ? await session.GetAsync<TripCheck>(id, cancellationToken) : null;
        var arrival = check?.ArrivalDate ?? DateOnly.FromDateTime(now.UtcDateTime);
        var consultation = check?.Id ?? Guid.CreateVersion7();
        await session.EnqueueAsync(application.HomeDeployment, MessageTypes.IssuerConsultationRequest, MessagePurposes.PreTravelCheck, application.HomeDraftId.ToString(),
            new IssuerConsultationRequestV1(application.HomeDraftId, consultation, arrival), now, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(Actor, "trip.issuer-consulted", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(DestinationApplication), TargetId: application.Id.ToString(), Purpose: MessagePurposes.PreTravelCheck, CorrelationId: consultation.ToString()), cancellationToken);
        return true;
    }

    /// <summary>Records the issuer's answer as the consultIssuer result; the caller then signals the run.</summary>
    public async Task<Guid> RecordIssuerAnswerAsync(string sender, IssuerConsultationResultV1 answer, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.Query<DestinationApplication>().SingleOrDefaultAsync(a => a.HomeDraftId == answer.DraftId, cancellationToken)
            ?? throw new InvalidOperationException($"No application for draft {answer.DraftId}.");
        if (application.HomeDeployment != sender)
        {
            throw new InvalidOperationException($"{sender} is not the home service of this application.");
        }

        var result = answer.Result is ActivityResults.Passed or ActivityResults.Review or ActivityResults.Failed ? answer.Result : "unavailable";
        var detail = answer.Reasons.Count == 0 ? $"{sender} re-confirmed the record" : $"{sender}: {string.Join(", ", answer.Reasons.Take(10))}";
        await session.SaveAsync(ExternalCheck.Create(Guid.CreateVersion7(), application.Id, WorkflowActivities.ConsultIssuer, CheckStatus.Completed, sender, answer.ConsultationId.ToString(), result, detail, timeProvider.GetUtcNow()), cancellationToken);
        return application.Id;
    }

    /// <summary>The home service did not answer in time.</summary>
    public Task RecordIssuerTimeoutAsync(DestinationApplication application, CancellationToken cancellationToken) =>
        unitOfWork.Session.SaveAsync(ExternalCheck.Create(Guid.CreateVersion7(), application.Id, WorkflowActivities.ConsultIssuer, CheckStatus.Unavailable, "node", null, "unavailable", $"{application.HomeDeployment} did not answer within {IssuerTimeout.TotalMinutes} minutes", timeProvider.GetUtcNow()), cancellationToken);

    public async Task<IReadOnlyList<TripCheckView>> ListAsync(Guid applicationId, CancellationToken cancellationToken) =>
        (await unitOfWork.Session.Query<TripCheck>().Where(c => c.ApplicationId == applicationId).OrderByDescending(c => c.RequestedAt).Take(50).ToListAsync(cancellationToken))
            .Select(View).ToList();

    /// <summary>
    /// ADR-063: an officer decides a trip the workflow held (auto-clear off). Only a trip awaiting an officer can be decided;
    /// "action needed" tells the traveller to contact the destination, and never revokes the pre-clearance.
    /// </summary>
    public async Task<TripCheckView> DecideAsync(Guid applicationId, Guid checkId, bool clear, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var check = await session.GetAsync<TripCheck>(checkId, LockMode.Upgrade, cancellationToken);
        if (check is null || check.ApplicationId != applicationId)
        {
            throw ServiceProblemException.NotFound("trip");
        }

        if (check.Status != TripCheckStatus.AwaitingOfficer)
        {
            throw ServiceProblemException.Conflict("trip-not-awaiting", "only a trip waiting for an officer can be decided");
        }

        var application = await session.GetAsync<DestinationApplication>(applicationId, cancellationToken);
        // ADR-085: the officer claims the case before deciding a trip of it.
        await CaseClaims.RequireAsync(session, applicationId, actor, timeProvider.GetUtcNow(), cancellationToken);
        check.DecidedBy = actor;
        await SendAsync(application, check, clear ? [] : [TripChecks.OfficerRefused], cancellationToken);
        if (!await session.Query<TripCheck>().AnyAsync(c => c.ApplicationId == applicationId && c.Id != checkId && c.Status == TripCheckStatus.AwaitingOfficer, cancellationToken))
        {
            await CaseClaims.CompleteStepAsync(session, applicationId, CaseClaims.TripReviewStep, timeProvider.GetUtcNow(), cancellationToken);
        }

        return View(check);
    }

    private async Task FinishAsync(DestinationApplication application, TripCheck check, IReadOnlyList<string> reasons, CancellationToken cancellationToken)
    {
        if (reasons.Count == 0 && !await AutoClearAsync(application, cancellationToken))
        {
            check.Status = TripCheckStatus.AwaitingOfficer;
            check.CompletedAt = null;
            await OpenReviewAsync(application, cancellationToken);
            await audit.AppendAsync(unitOfWork.Session, new AuditEntry(Actor, "trip.awaiting-officer", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(TripCheck), TargetId: check.Id.ToString(), Purpose: MessagePurposes.PreTravelCheck, CorrelationId: application.HomeDraftId.ToString()), cancellationToken);
            return;
        }

        await SendAsync(application, check, reasons, cancellationToken);
    }

    /// <summary>ADR-085: a held trip opens one officer task on the case, so it is in the queue and can be claimed.</summary>
    private async Task OpenReviewAsync(DestinationApplication application, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var instance = await session.Query<WorkflowInstance>().SingleOrDefaultAsync(i => i.ApplicationId == application.Id, cancellationToken);
        if (instance is null || (await CaseClaims.OpenTasksAsync(session, application.Id, cancellationToken)).Any(t => t.StepId == CaseClaims.TripReviewStep))
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        await CaseClaims.OpenAsync(session, ReviewTask.Create(Guid.CreateVersion7(), application.Id, instance.Id, CaseClaims.TripReviewStep, Core.Services.Security.Roles.Officer, now), now, cancellationToken);
    }

    /// <summary>The workflow's auto-clear switch (ADR-063), of the variant the application runs; true when there is no run.</summary>
    private async Task<bool> AutoClearAsync(DestinationApplication application, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var instance = await session.Query<WorkflowInstance>().SingleOrDefaultAsync(i => i.ApplicationId == application.Id, cancellationToken);
        var product = await session.GetAsync<ProductVersion>(instance?.ProductVersionId ?? application.ProductVersionId, cancellationToken);
        return product is null || ProductDefinition.Parse(product.DefinitionJson).WorkflowFor(instance?.Variant, instance?.WorkflowJson).TripAutoClear;
    }

    private async Task SendAsync(DestinationApplication application, TripCheck check, IReadOnlyList<string> reasons, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        check.Status = reasons.Count == 0 ? TripCheckStatus.Clear : TripCheckStatus.ActionNeeded;
        check.Reasons = reasons.Count == 0 ? null : string.Join(',', reasons);
        check.CompletedAt = now;
        var result = new TripCheckResultV1(application.HomeDraftId, check.HomeTripId, reasons.Count == 0 ? TripChecks.Clear : TripChecks.ActionNeeded, reasons, now);
        await session.EnqueueAsync(application.HomeDeployment, MessageTypes.TripCheckResult, MessagePurposes.PreTravelCheck, application.HomeDraftId.ToString(), result, now, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(check.DecidedBy ?? Actor, "trip.answered", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(TripCheck), TargetId: check.Id.ToString(), Reason: result.Result + (reasons.Count == 0 ? string.Empty : $": {check.Reasons}"), Purpose: MessagePurposes.PreTravelCheck, CorrelationId: application.HomeDraftId.ToString()), cancellationToken);
    }

    private static TripCheckView View(TripCheck c) => new(c.Id, c.Mode, c.Carrier, c.ServiceNumber, c.ArrivalDate, c.Status.ToString(), string.IsNullOrEmpty(c.Reasons) ? [] : c.Reasons.Split(','), c.RequestedAt, c.CompletedAt,
        c.DepartureAt, c.Purpose, c.StayDays, c.IdentityRechecked, c.DecidedBy);

    private static string? Trim(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().Length > max ? value.Trim()[..max] : value.Trim();
}
