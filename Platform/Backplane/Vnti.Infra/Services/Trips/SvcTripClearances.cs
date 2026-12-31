using Vnti.Core.Services.Identity;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Common;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;

namespace Vnti.Infra.Services.Trips;

/// <summary>
/// Where a trip clearance stands, as both portal tabs show it (OP item 16): checking, clear, action needed, or no answer in
/// time (still checking when the traveller's arrival day has passed; the border then processes the traveller normally).
/// </summary>
public static class TripClearanceStates
{
    public const string Checking = "Checking";
    public const string Clear = "Clear";
    public const string ActionNeeded = "ActionNeeded";
    public const string NoAnswerInTime = "NoAnswerInTime";

    /// <summary>ADR-087: only in the list of the country's own travellers; the destination does not have the trip yet.</summary>
    public const string WaitingEntryRight = "WaitingEntryRight";

    /// <summary>ADR-093: only in the destination's list: an officer must decide this trip before it arrives.</summary>
    public const string NeedsOfficer = "NeedsOfficer";

    /// <summary>ADR-093: the passport was replaced after the traveller asked; clearance must be asked again.</summary>
    public const string PassportChanged = "PassportChanged";

    /// <summary>ADR-098: the traveller cancelled the trip; listed only when asked for.</summary>
    public const string Cancelled = "Cancelled";
    public static readonly IReadOnlyList<string> All = [Checking, Clear, ActionNeeded, NoAnswerInTime, WaitingEntryRight, NeedsOfficer, PassportChanged, Cancelled];

    public static string Of(TripCheckStatus status, DateOnly arrival, DateOnly today, string? reasons = null) => status switch
    {
        TripCheckStatus.Clear => Clear,
        TripCheckStatus.ActionNeeded => reasons == TripChecks.DocumentReplaced ? PassportChanged : ActionNeeded,
        TripCheckStatus.Cancelled => Cancelled,
        TripCheckStatus.AwaitingOfficer when arrival >= today => NeedsOfficer,
        _ => arrival < today ? NoAnswerInTime : Checking,
    };

    public static string Of(TripStatus status, DateOnly arrival, DateOnly today, string? reasons = null) => status switch
    {
        TripStatus.Clear => Clear,
        TripStatus.ActionNeeded => reasons == TripChecks.DocumentReplaced ? PassportChanged : ActionNeeded,
        TripStatus.WaitingEntryRight => WaitingEntryRight,
        TripStatus.Cancelled => Cancelled,
        _ => arrival < today ? NoAnswerInTime : Checking,
    };

    public static void Require(string? state)
    {
        if (state is { Length: > 0 } s && !All.Contains(s))
        {
            throw ServiceProblemException.Invalid("status-unknown", $"status is one of {string.Join(", ", All)}");
        }
    }
}

/// <summary>A trip coming to this country, for the destination's "Coming to us" tab.</summary>
public sealed record ArrivingTripView(Guid Id, Guid ApplicationId, string ApplicationNumber, string ApplicantName, string Nationality, DateOnly ArrivalDate, DateOnly? DepartureDate,
    string Mode, string? Carrier, string? ServiceNumber, string? Purpose, int? StayDays, string Status, bool AwaitingOfficer, DateTimeOffset RequestedAt, Guid? PhotoId = null);

/// <summary>
/// OP item 16 (BRD-002): every trip clearance asked of this country. Each destination sees only trips to itself (its own
/// trip checks). ADR-093: searched by arrival day, the nearest first; the trips an officer must decide come before all others,
/// whatever the days say. Only trips of cases the person may see (ADR-095). Every listing is audited.
/// </summary>
public sealed class SvcTripClearances(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, Settings.CountrySettingsCache settings, TimeProvider timeProvider, CaseAccess access)
{
    public const int MaxPageSize = 100;

    public async Task<(IReadOnlyList<ArrivingTripView> Items, int Total)> ArrivingAsync(string? from, string? to, string? status, int page, int size, string actor, CancellationToken cancellationToken)
    {
        TripClearanceStates.Require(status);
        var zone = ((await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings()).Zone;
        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).Date);
        var (first, last) = DateRange.Arrivals(from, to, today);
        var session = unitOfWork.Session;
        var query = session.Query<TripCheck>();
        if (!access.SeesAll)
        {
            var visible = access.Visible(session.Query<DestinationApplication>());
            query = query.Where(c => visible.Any(a => a.Id == c.ApplicationId));
        }

        // The ones that wait for a decision are never hidden by the days or lost behind a page.
        var waitingFirst = string.IsNullOrEmpty(status) || status == TripClearanceStates.NeedsOfficer;
        query = waitingFirst
            ? query.Where(c => (c.ArrivalDate >= first && c.ArrivalDate <= last) || (c.Status == TripCheckStatus.AwaitingOfficer && c.ArrivalDate >= today))
            : query.Where(c => c.ArrivalDate >= first && c.ArrivalDate <= last);
        query = status == TripClearanceStates.Cancelled ? query.Where(c => c.Status == TripCheckStatus.Cancelled) : query.Where(c => c.Status != TripCheckStatus.Cancelled);
        query = status switch
        {
            TripClearanceStates.WaitingEntryRight => query.Where(_ => false),
            TripClearanceStates.NeedsOfficer => query.Where(c => c.Status == TripCheckStatus.AwaitingOfficer && c.ArrivalDate >= today),
            TripClearanceStates.Clear => query.Where(c => c.Status == TripCheckStatus.Clear),
            TripClearanceStates.PassportChanged => query.Where(c => c.Status == TripCheckStatus.ActionNeeded && c.Reasons == TripChecks.DocumentReplaced),
            TripClearanceStates.ActionNeeded => query.Where(c => c.Status == TripCheckStatus.ActionNeeded && (c.Reasons == null || c.Reasons != TripChecks.DocumentReplaced)),
            TripClearanceStates.NoAnswerInTime => query.Where(c => c.Status != TripCheckStatus.Clear && c.Status != TripCheckStatus.ActionNeeded && c.ArrivalDate < today),
            TripClearanceStates.Checking => query.Where(c => (c.Status == TripCheckStatus.Queued || c.Status == TripCheckStatus.Running) && c.ArrivalDate >= today),
            _ => query,
        };

        size = Math.Clamp(size, 1, MaxPageSize);
        page = Math.Max(1, page);
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderBy(c => c.Status == TripCheckStatus.AwaitingOfficer && c.ArrivalDate >= today ? 0 : 1).ThenBy(c => c.ArrivalDate >= today ? 0 : 1).ThenBy(c => c.ArrivalDate).ThenBy(c => c.RequestedAt)
            .Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken);
        var ids = rows.Select(r => r.ApplicationId).Distinct().ToList();
        var applications = ids.Count == 0 ? [] : await session.Query<DestinationApplication>().Where(a => ids.Contains(a.Id)).ToListAsync(cancellationToken);
        var byId = applications.ToDictionary(a => a.Id);
        // ADR-076: the selfie of each trip on the page, or the one of its application when the trip has none.
        var pictures = ids.Count == 0 ? [] : (await session.Query<CaseAttachment>()
            .Where(p => ids.Contains(p.ApplicationId) && p.RequirementCode.StartsWith("face:") && (p.ContentProtected != null || p.ContentKey != null))
            .Select(p => new { p.Id, p.ApplicationId, p.RequirementCode }).ToListAsync(cancellationToken));
        await audit.AppendAsync(session, new AuditEntry(actor, "trip-clearances.listed", AuditOutcomes.Succeeded, TargetType: nameof(TripCheck),
            Reason: $"{rows.Count} of {total}; status {status ?? "any"}; arrivals {first:yyyy-MM-dd} to {last:yyyy-MM-dd}", Purpose: MessagePurposes.ApplicationProcessing), cancellationToken);
        return (rows.Select(r =>
        {
            var a = byId.GetValueOrDefault(r.ApplicationId);
            var name = a is null || a.ContentRedactedAt is not null ? string.Empty : caseStatus.ApplicantName(a);
            return new ArrivingTripView(r.Id, r.ApplicationId, a?.ApplicationNumber ?? string.Empty, name, a?.Nationality ?? string.Empty, r.ArrivalDate, r.DepartureDate,
                r.Mode, r.Carrier, r.ServiceNumber, r.Purpose, r.StayDays, TripClearanceStates.Of(r.Status, r.ArrivalDate, today, r.Reasons), r.Status == TripCheckStatus.AwaitingOfficer && r.ArrivalDate >= today, r.RequestedAt,
                (pictures.FirstOrDefault(p => p.RequirementCode == FacePhotos.Trip(r.Id)) ?? pictures.FirstOrDefault(p => p.ApplicationId == r.ApplicationId && p.RequirementCode == FacePhotos.Live))?.Id);
        }).ToList(), total);
    }
}
