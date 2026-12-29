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
    public static readonly IReadOnlyList<string> All = [Checking, Clear, ActionNeeded, NoAnswerInTime, WaitingEntryRight];

    public static string Of(TripCheckStatus status, DateOnly arrival, DateOnly today) => status switch
    {
        TripCheckStatus.Clear => Clear,
        TripCheckStatus.ActionNeeded => ActionNeeded,
        _ => arrival < today ? NoAnswerInTime : Checking,
    };

    public static string Of(TripStatus status, DateOnly arrival, DateOnly today) => status switch
    {
        TripStatus.Clear => Clear,
        TripStatus.ActionNeeded => ActionNeeded,
        TripStatus.WaitingEntryRight => WaitingEntryRight,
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
public sealed record ArrivingTripView(Guid Id, Guid ApplicationId, string ApplicationNumber, string ApplicantName, string Nationality, DateOnly ArrivalDate, DateTimeOffset? DepartureAt,
    string Mode, string? Carrier, string? ServiceNumber, string? Purpose, int? StayDays, string Status, bool AwaitingOfficer, DateTimeOffset RequestedAt, Guid? PhotoId = null);

/// <summary>
/// OP item 16 (BRD-002): every trip clearance asked of this country. Each destination sees only trips to itself (its own
/// trip checks); the request date range is the country's local days. Every listing is audited.
/// </summary>
public sealed class SvcTripClearances(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, Settings.CountrySettingsCache settings, TimeProvider timeProvider)
{
    public const int MaxPageSize = 100;

    public async Task<(IReadOnlyList<ArrivingTripView> Items, int Total)> ArrivingAsync(string? from, string? to, string? status, int page, int size, string actor, CancellationToken cancellationToken)
    {
        TripClearanceStates.Require(status);
        var zone = ((await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings()).Zone;
        var now = timeProvider.GetUtcNow();
        var range = DateRange.Parse(from, to, zone, now);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).Date);
        var session = unitOfWork.Session;
        var query = session.Query<TripCheck>();
        if (range is not null)
        {
            query = query.Where(c => c.RequestedAt >= range.From && c.RequestedAt < range.To);
        }

        query = status switch
        {
            TripClearanceStates.WaitingEntryRight => query.Where(_ => false),
            TripClearanceStates.Clear => query.Where(c => c.Status == TripCheckStatus.Clear),
            TripClearanceStates.ActionNeeded => query.Where(c => c.Status == TripCheckStatus.ActionNeeded),
            TripClearanceStates.NoAnswerInTime => query.Where(c => c.Status != TripCheckStatus.Clear && c.Status != TripCheckStatus.ActionNeeded && c.ArrivalDate < today),
            TripClearanceStates.Checking => query.Where(c => c.Status != TripCheckStatus.Clear && c.Status != TripCheckStatus.ActionNeeded && c.ArrivalDate >= today),
            _ => query,
        };

        size = Math.Clamp(size, 1, MaxPageSize);
        page = Math.Max(1, page);
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(c => c.RequestedAt).Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken);
        var ids = rows.Select(r => r.ApplicationId).Distinct().ToList();
        var applications = ids.Count == 0 ? [] : await session.Query<DestinationApplication>().Where(a => ids.Contains(a.Id)).ToListAsync(cancellationToken);
        var byId = applications.ToDictionary(a => a.Id);
        // ADR-076: the selfie of each trip on the page, or the one of its application when the trip has none.
        var pictures = ids.Count == 0 ? [] : (await session.Query<CaseAttachment>()
            .Where(p => ids.Contains(p.ApplicationId) && p.RequirementCode.StartsWith("face:") && (p.ContentProtected != null || p.ContentKey != null))
            .Select(p => new { p.Id, p.ApplicationId, p.RequirementCode }).ToListAsync(cancellationToken));
        await audit.AppendAsync(session, new AuditEntry(actor, "trip-clearances.listed", AuditOutcomes.Succeeded, TargetType: nameof(TripCheck),
            Reason: $"{rows.Count} of {total}; status {status ?? "any"}; {from ?? "-"} to {to ?? "-"}", Purpose: MessagePurposes.ApplicationProcessing), cancellationToken);
        return (rows.Select(r =>
        {
            var a = byId.GetValueOrDefault(r.ApplicationId);
            var name = a is null || a.ContentRedactedAt is not null ? string.Empty : caseStatus.ApplicantName(a);
            return new ArrivingTripView(r.Id, r.ApplicationId, a?.ApplicationNumber ?? string.Empty, name, a?.Nationality ?? string.Empty, r.ArrivalDate, r.DepartureAt,
                r.Mode, r.Carrier, r.ServiceNumber, r.Purpose, r.StayDays, TripClearanceStates.Of(r.Status, r.ArrivalDate, today), r.Status == TripCheckStatus.AwaitingOfficer, r.RequestedAt,
                (pictures.FirstOrDefault(p => p.RequirementCode == FacePhotos.Trip(r.Id)) ?? pictures.FirstOrDefault(p => p.ApplicationId == r.ApplicationId && p.RequirementCode == FacePhotos.Live))?.Id);
        }).ToList(), total);
    }
}
