using Vnti.Core.Services.Movement;

namespace Vnti.UnitTests.Trips;

/// <summary>ADR-090: bookings, airline events and crossings stand beside the trip they belong to.</summary>
public sealed class TripJourneysTests
{
    private static readonly Guid January = Guid.NewGuid();
    private static readonly Guid February = Guid.NewGuid();
    private static readonly DeclaredTrip[] Trips = [new(January, new DateOnly(2027, 1, 14)), new(February, new DateOnly(2027, 2, 20))];

    private static TravelRecord At(string kind, int month, int day, int hour) => new(kind, new DateTimeOffset(2027, month, day, hour, 0, 0, TimeSpan.Zero), new DateOnly(2027, month, day));

    [Fact]
    public void A_whole_trip_is_one_journey_in_time_order()
    {
        var booking = new TravelRecord(TravelKinds.Booked, new DateTimeOffset(2027, 1, 8, 9, 0, 0, TimeSpan.Zero), new DateOnly(2027, 1, 14), Flight: "XX123", Reference: "SYN123", Until: new DateOnly(2027, 1, 22));
        var journeys = TripJourneys.Build(Trips, [At(TravelKinds.Left, 1, 22, 9), At(TravelKinds.Entered, 1, 14, 13), At("boarded", 1, 14, 6), At("checkedIn", 1, 22, 6), booking]);

        Assert.Equal([February, January], journeys.Select(j => j.CheckId!.Value));
        Assert.Empty(journeys[0].Records);
        // The check-in of 22 January is the way out: the traveller was in the country.
        Assert.Equal(["booked", "boarded", "entered", "checkedIn", "left"], journeys[1].Records.Select(r => r.Kind));
    }

    [Fact]
    public void An_arrival_one_day_late_still_belongs_to_the_declared_trip() =>
        Assert.Equal(["entered"], TripJourneys.Build(Trips, [At(TravelKinds.Entered, 1, 15, 2)]).Single(j => j.CheckId == January).Records.Select(r => r.Kind));

    [Fact]
    public void A_journey_nobody_declared_stands_on_its_own()
    {
        var journeys = TripJourneys.Build(Trips, [At("boarded", 3, 5, 6), At(TravelKinds.Entered, 3, 5, 12), At(TravelKinds.Left, 3, 9, 12)]);

        var own = Assert.Single(journeys, j => j.CheckId is null);
        Assert.Equal(new DateOnly(2027, 3, 5), own.ArrivalDate);
        Assert.Equal(["boarded", "entered", "left"], own.Records.Select(r => r.Kind));
        Assert.All(journeys.Where(j => j.CheckId is not null), j => Assert.Empty(j.Records));
    }

    [Fact]
    public void An_exit_without_an_entry_goes_to_the_latest_trip_that_had_begun() =>
        Assert.Equal(January, TripJourneys.Build(Trips, [At(TravelKinds.Left, 1, 25, 9)]).Single(j => j.Records.Count > 0).CheckId);

    [Fact]
    public void A_missing_exit_does_not_pull_the_next_trips_flight_to_the_earlier_one() =>
        Assert.Equal(["boarded", "entered"], TripJourneys.Build(Trips, [At(TravelKinds.Entered, 1, 14, 13), At("boarded", 2, 20, 6), At(TravelKinds.Entered, 2, 20, 12)]).Single(j => j.CheckId == February).Records.Select(r => r.Kind));

    [Fact]
    public void Without_records_or_trips_there_is_nothing() => Assert.Empty(TripJourneys.Build([], []));
}
