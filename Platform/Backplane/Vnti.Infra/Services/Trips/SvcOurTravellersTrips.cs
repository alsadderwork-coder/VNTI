using Vnti.Core.Services;
using Vnti.Core.Services.Identity;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Common;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Travellers;

namespace Vnti.Infra.Services.Trips;

/// <summary>One trip clearance request of a profile holder, for the hosting country's "Our travellers" tab: status only.</summary>
public sealed record OurTravellerTripView(Guid Id, Guid TravellerId, string? TravellerName, string Destination, DateOnly ArrivalDate, string Status, DateTimeOffset RequestedAt, bool HasPhoto = false);

/// <summary>
/// OP item 16 (BRD-002): the hosting country (the profile owner) sees its profile holders' trip clearance requests to
/// every destination: destination, date and status. Never the destination's reasons. Own permission (profiles.trips,
/// mapped to trips.read here), every listing audited in the profile store's chain; the traveller consent text says so.
/// </summary>
public sealed class SvcOurTravellersTrips(UnitOfWork vault, SvcAudit vaultAudit, SvcProfile profiles, SvcFacePhotos photos, Settings.CountrySettingsCache settings, TimeProvider timeProvider)
{
    public const int MaxPageSize = 100;

    public async Task<(IReadOnlyList<OurTravellerTripView> Items, int Total)> ListAsync(string? from, string? to, string? destination, string? status, int page, int size, string actor, CancellationToken cancellationToken)
    {
        TripClearanceStates.Require(status);
        var zone = ((await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new Settings.CaseHandlingSettings()).Zone;
        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).Date);
        var (first, last) = DateRange.Arrivals(from, to, today);
        var session = vault.Session;
        var query = session.Query<TravellerTrip>().Where(t => t.Status != TripStatus.Cancelled && t.ArrivalDate >= first && t.ArrivalDate <= last);

        if (destination is { Length: > 0 } d)
        {
            var code = d.Trim().ToUpperInvariant();
            query = query.Where(t => t.Destination == code);
        }

        query = status switch
        {
            TripClearanceStates.WaitingEntryRight => query.Where(t => t.Status == TripStatus.WaitingEntryRight),
            TripClearanceStates.Clear => query.Where(t => t.Status == TripStatus.Clear),
            TripClearanceStates.PassportChanged => query.Where(t => t.Status == TripStatus.ActionNeeded && t.Reasons == Core.Services.Messaging.TripChecks.DocumentReplaced),
            TripClearanceStates.ActionNeeded => query.Where(t => t.Status == TripStatus.ActionNeeded && (t.Reasons == null || t.Reasons != Core.Services.Messaging.TripChecks.DocumentReplaced)),
            TripClearanceStates.NeedsOfficer => query.Where(_ => false),
            TripClearanceStates.NoAnswerInTime => query.Where(t => t.Status == TripStatus.Checking && t.ArrivalDate < today),
            TripClearanceStates.Checking => query.Where(t => t.Status == TripStatus.Checking && t.ArrivalDate >= today),
            _ => query,
        };

        size = Math.Clamp(size, 1, MaxPageSize);
        page = Math.Max(1, page);
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderBy(t => t.ArrivalDate >= today ? 0 : 1).ThenBy(t => t.ArrivalDate).ThenBy(t => t.CreatedAt).Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken);
        var ids = rows.Select(r => r.TravellerId).Distinct().ToList();
        var travellers = ids.Count == 0 ? new Dictionary<Guid, Traveller>() : (await session.Query<Traveller>().Where(t => ids.Contains(t.Id)).ToListAsync(cancellationToken)).ToDictionary(t => t.Id);
        var codes = rows.Select(r => FacePhotos.Trip(r.Id)).ToList();
        var withPhoto = codes.Count == 0 ? [] : (await session.Query<TravellerAttachment>().Where(a => codes.Contains(a.RequirementCode) && (a.ContentProtected != null || a.ContentKey != null)).Select(a => a.RequirementCode).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        await vaultAudit.AppendAsync(session, new AuditEntry(actor, "trips.listed", AuditOutcomes.Succeeded, TargetType: nameof(TravellerTrip),
            Reason: $"{rows.Count} of {total}; destination {destination ?? "any"}; status {status ?? "any"}; arrivals {first:yyyy-MM-dd} to {last:yyyy-MM-dd}", Purpose: "trip-oversight"), cancellationToken);
        return (rows.Select(r =>
        {
            var personal = travellers.TryGetValue(r.TravellerId, out var t) ? profiles.ReadPersonal(t) : null;
            return new OurTravellerTripView(r.Id, r.TravellerId, personal is null ? null : $"{personal.GivenNames} {personal.Surname}", r.Destination, r.ArrivalDate,
                TripClearanceStates.Of(r.Status, r.ArrivalDate, today, r.Reasons), r.CreatedAt, withPhoto.Contains(FacePhotos.Trip(r.Id)));
        }).ToList(), total);
    }

    /// <summary>ADR-076: the selfie of one of our travellers' trips. Every opening is audited.</summary>
    public async Task<(string MediaType, byte[] Content)> OpenPhotoAsync(Guid tripId, string actor, CancellationToken cancellationToken)
    {
        var trip = await vault.Session.GetAsync<TravellerTrip>(tripId, cancellationToken) ?? throw ServiceProblemException.NotFound("trip");
        return await photos.OpenAsync(trip.TravellerId, FacePhotos.Trip(trip.Id), actor, "trip-oversight", cancellationToken);
    }
}
