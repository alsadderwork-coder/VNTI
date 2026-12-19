using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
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

namespace Vnti.Infra.Services.Assessments;

public sealed record ScreeningHitView(
    Guid Id,
    string Source,
    string SourceKind,
    string ListVersion,
    string MatchType,
    decimal Confidence,
    string MatchAttributes,
    DateTimeOffset ObservedAt,
    ScreeningHitStatus Status,
    string? ResolvedBy,
    string? Resolution,
    DateTimeOffset? ResolvedAt,
    string? MatchedName = null);

public sealed record ScreeningResolutionInput(ScreeningHitStatus Resolution, string Reason);

/// <summary>
/// Screening inside the node (FR-SEC-001..010): runs the configured sources, keeps every hit with
/// its provenance, lets an officer resolve hits, and re-screens active authorisations on a schedule
/// without ever changing an authorisation by itself.
/// </summary>
public sealed class SvcScreening(
    UnitOfWork unitOfWork,
    SvcAudit audit,
    IScreeningProvider screening,
    TimeProvider timeProvider)
{
    public const string RescreeningStep = "rescreening";
    public const string Provider = "node-screening";

    /// <summary>
    /// Runs screening for an application and stores the check and its hits. Hits already recorded for
    /// the application (same source, type and attributes) are not stored again; the returned hits are the new ones.
    /// </summary>
    public async Task<(ExternalCheck Check, IReadOnlyList<ScreeningHit> Hits)> RunAsync(DestinationApplication application, SubmissionPackageV1 package, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        // ADR-063 (walkthrough item 11): the passport name and every name variant this destination received (native
        // script, alias, previous) are screened; the result is the worst of them and each hit says which name matched.
        var sources = new List<ScreeningSourceStatus>();
        var found = new List<(ScreeningHitData Hit, string Name)>();
        string? reference = null;
        foreach (var (label, given, surname) in NamesOf(package.Applicant))
        {
            var outcome = await screening.ScreenAsync(new ScreeningRequest(package.SubjectId, given, surname, package.Applicant.DateOfBirth, package.Applicant.Nationality), cancellationToken);
            reference ??= outcome.Result.Reference;
            sources.AddRange(outcome.Sources);
            found.AddRange(outcome.Hits.Select(h => (h, label)));
        }

        var result = ScreeningAggregation.Combine(sources, found.Select(f => f.Hit).ToList(), reference);
        var now = timeProvider.GetUtcNow();
        var detail = string.Join("; ", sources.DistinctBy(s => (s.Source, s.Available)).Select(s => $"{s.Source} ({s.Kind}) {(s.Available ? s.ListVersion : "unavailable")}"));
        var check = ExternalCheck.Create(Guid.CreateVersion7(), application.Id, CheckKinds.Screening, result.Status, Provider, result.Reference, result.ResultCode, detail.Length == 0 ? null : detail, now);
        await session.SaveAsync(check, cancellationToken);
        var known = (await session.Query<ScreeningHit>().Where(x => x.ApplicationId == application.Id).Select(x => x.Signature).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        var hits = new List<ScreeningHit>();
        foreach (var (h, name) in found)
        {
            // The passport name keeps the signature it always had, so earlier hits are recognised on re-screening.
            var signature = ScreeningAggregation.Signature(h.Source, h.ListVersion, h.MatchType, h.MatchAttributes) + (name == PassportName ? string.Empty : $"|{name}");
            if (!known.Add(signature))
            {
                continue;
            }

            var hit = ScreeningHit.Create(
                Guid.CreateVersion7(), application.Id, check.Id, h.Source, h.SourceKind.ToString(), h.ListVersion,
                h.MatchType == ScreeningAggregation.HitMatch ? ScreeningAggregation.HitMatch : ScreeningAggregation.HitPossibleMatch,
                Math.Clamp(h.Confidence, 0m, 1m), Truncate(h.MatchAttributes, 1000), signature, now);
            hit.MatchedName = name;
            await session.SaveAsync(hit, cancellationToken);
            hits.Add(hit);
        }

        return (check, hits);
    }

    public const string PassportName = "passport";

    /// <summary>The names to screen: the passport name first, then each distinct variant as "purpose:script".</summary>
    public static IEnumerable<(string Label, string GivenNames, string Surname)> NamesOf(ApplicantData applicant)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { $"{applicant.GivenNames}|{applicant.Surname}" };
        yield return (PassportName, applicant.GivenNames, applicant.Surname);
        foreach (var variant in applicant.Names ?? [])
        {
            if (seen.Add($"{variant.GivenNames}|{variant.Surname}"))
            {
                yield return (Truncate($"{variant.Purpose}:{variant.Script}", 40), variant.GivenNames, variant.Surname);
            }
        }
    }

    public async Task<IReadOnlyList<ScreeningHitView>> HitsAsync(Guid applicationId, CancellationToken cancellationToken) =>
        (await unitOfWork.Session.Query<ScreeningHit>().Where(h => h.ApplicationId == applicationId).OrderBy(h => h.ObservedAt).ToListAsync(cancellationToken))
            .Select(ToView).ToList();

    /// <param name="supervisor">OP item 15: the caller holds applications.supervise and may resolve a hit on a case they have not claimed.</param>
    public async Task<ScreeningHitView> ResolveAsync(Guid applicationId, Guid hitId, ScreeningResolutionInput input, string actor, CancellationToken cancellationToken, bool supervisor = false)
    {
        if (input.Resolution == ScreeningHitStatus.Unresolved)
        {
            throw ServiceProblemException.Invalid("resolution", "choose Confirmed, FalsePositive or Stale");
        }

        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length > 2000)
        {
            throw ServiceProblemException.Invalid("reason", "a reason is required");
        }

        var session = unitOfWork.Session;
        var hit = await session.GetAsync<ScreeningHit>(hitId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (hit is null || hit.ApplicationId != applicationId)
        {
            throw ServiceProblemException.NotFound("screening hit");
        }

        if (hit.Status != ScreeningHitStatus.Unresolved)
        {
            throw ServiceProblemException.Conflict("resolved", "this hit is already resolved");
        }

        // OP item 15: only the officer holding the case's claim, or a supervisor, marks a hit.
        if (!supervisor)
        {
            var task = await session.Query<ReviewTask>().Where(t => t.ApplicationId == applicationId && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed)).FirstOrDefaultAsync(cancellationToken);
            if (task is null)
            {
                throw ServiceProblemException.Forbidden("supervisor-only", "no officer holds this case; a supervisor resolves its hits");
            }

            if (task.Status != ReviewTaskStatus.Claimed || task.ClaimedBy != actor)
            {
                throw task.Status == ReviewTaskStatus.Open
                    ? ServiceProblemException.Conflict("claim-first", "claim the case before resolving its hits")
                    : ServiceProblemException.Conflict("claimed", "another officer has claimed this case");
            }

            task.LastActivityAt = timeProvider.GetUtcNow();
        }

        var now = timeProvider.GetUtcNow();
        hit.Status = input.Resolution;
        hit.ResolvedBy = actor;
        hit.Resolution = input.Reason.Trim();
        hit.ResolvedAt = now;
        await audit.AppendAsync(session, new AuditEntry(actor, "screening.hit-resolved", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), TargetId: applicationId.ToString(), Reason: $"{hit.Source}: {input.Resolution}; {hit.Resolution}"), cancellationToken);

        // A re-screening review ends when its hits are resolved. The authorisation itself is changed only by an officer.
        var open = await session.Query<ScreeningHit>().AnyAsync(h => h.ApplicationId == applicationId && h.Status == ScreeningHitStatus.Unresolved, cancellationToken);
        if (!open)
        {
            foreach (var task in await session.Query<ReviewTask>().Where(t => t.ApplicationId == applicationId && t.StepId == RescreeningStep && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed)).ToListAsync(cancellationToken))
            {
                task.Status = ReviewTaskStatus.Completed;
                task.CompletedAt = now;
            }
        }

        return ToView(hit);
    }

    private static ScreeningHitView ToView(ScreeningHit h) =>
        new(h.Id, h.Source, h.SourceKind, h.ListVersion, h.MatchType, h.Confidence, h.MatchAttributes, h.ObservedAt, h.Status, h.ResolvedBy, h.Resolution, h.ResolvedAt, h.MatchedName);

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max];
}
