using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Movement;
using Vnti.Infra.NHibernate;

namespace Vnti.Infra.Services.Movement;

/// <summary>ADR-090: the travel of one case, one journey for each trip.</summary>
/// <param name="EntriesUsed">Entries recorded on the case's authorisation, corrected and reversed ones left out.</param>
/// <param name="MaxEntries">Null: no limit.</param>
public sealed record CaseTravelView(IReadOnlyList<TripJourney> Journeys, int EntriesUsed, int? MaxEntries);

/// <summary>
/// ADR-090: reads, for the officer of a case, what this country's own feeds recorded on the case's authorisation: bookings,
/// airline events and border crossings. Read only; a country that connects no feed gets the declared trips alone.
/// </summary>
public sealed class SvcCaseTravel(UnitOfWork unitOfWork)
{
    private const int Max = 200;

    public async Task<CaseTravelView> ForCaseAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        if (!await session.Query<DestinationApplication>().AnyAsync(a => a.Id == applicationId, cancellationToken))
        {
            throw ServiceProblemException.NotFound("application");
        }

        var trips = await session.Query<TripCheck>().Where(c => c.ApplicationId == applicationId).OrderByDescending(c => c.RequestedAt).Take(50)
            .Select(c => new DeclaredTrip(c.Id, c.ArrivalDate)).ToListAsync(cancellationToken);
        var authorisation = await session.Query<Authorisation>().Where(a => a.ApplicationId == applicationId).Select(a => new { a.Id, a.MaxEntries }).SingleOrDefaultAsync(cancellationToken);
        if (authorisation is null)
        {
            return new CaseTravelView(TripJourneys.Build(trips, []), 0, null);
        }

        var crossings = await session.Query<MovementEvent>().Where(e => e.AuthorisationId == authorisation.Id && e.State == MovementState.Active).OrderByDescending(e => e.EventTime).Take(Max).ToListAsync(cancellationToken);
        var airline = await session.Query<AirlineEvent>().Where(e => e.AuthorisationId == authorisation.Id).OrderByDescending(e => e.EventTime).Take(Max).ToListAsync(cancellationToken);
        var bookings = await session.Query<PassengerBooking>().Where(b => b.AuthorisationId == authorisation.Id).OrderByDescending(b => b.ExpectedArrival).Take(Max).ToListAsync(cancellationToken);
        var used = await session.Query<MovementEvent>().CountAsync(e => e.AuthorisationId == authorisation.Id && e.Direction == MovementDirection.Entry && e.State == MovementState.Active, cancellationToken);
        var records = crossings.Select(e => new TravelRecord(e.Direction == MovementDirection.Entry ? TravelKinds.Entered : TravelKinds.Left, e.EventTime, DayOf(e.EventTime), e.Checkpoint))
            .Concat(airline.Select(e => new TravelRecord(JsonNamingPolicy.CamelCase.ConvertName(e.EventType.ToString()), e.EventTime, DayOf(e.EventTime), Flight: e.Flight)))
            .Concat(bookings.Select(b => new TravelRecord(TravelKinds.Booked, b.ReceivedAt, b.ExpectedArrival, Flight: b.InboundFlight, Reference: b.BookingReference, Until: b.ExpectedDeparture)));
        return new CaseTravelView(TripJourneys.Build(trips, records), used, authorisation.MaxEntries);
    }

    private static DateOnly DayOf(DateTimeOffset at) => DateOnly.FromDateTime(at.UtcDateTime);
}
