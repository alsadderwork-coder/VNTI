namespace Vnti.Core.Services.Movement;

/// <summary>A trip the traveller declared, as the anchor of a journey.</summary>
public sealed record DeclaredTrip(Guid CheckId, DateOnly ArrivalDate);

/// <summary>One record from this country's own feeds: a booking, an airline event or a border crossing.</summary>
/// <param name="Kind">One of <see cref="TravelKinds"/>.</param>
/// <param name="At">When it happened; for a booking, when the record was received.</param>
/// <param name="Day">The day the record is about: the expected arrival of a booking, otherwise the day of <paramref name="At"/>.</param>
/// <param name="Place">Checkpoint of a crossing.</param>
/// <param name="Flight">Flight of a booking or an airline event.</param>
/// <param name="Reference">Booking reference.</param>
/// <param name="Until">Expected departure of a booking.</param>
public sealed record TravelRecord(string Kind, DateTimeOffset At, DateOnly Day, string? Place = null, string? Flight = null, string? Reference = null, DateOnly? Until = null);

/// <summary>What belongs to one trip, in time order. No check id: the feeds know a journey the traveller never declared.</summary>
public sealed record TripJourney(Guid? CheckId, DateOnly ArrivalDate, IReadOnlyList<TravelRecord> Records);

public static class TravelKinds
{
    public const string Booked = "booked";
    public const string Entered = "entered";
    public const string Left = "left";
}

/// <summary>
/// ADR-090: puts the records of the national feeds beside the trip they belong to, for the officer's reading only. Nothing
/// is counted or judged (OP item 16 withdrew stay counting). An airline event is never proof of a crossing (FR-MOV-004).
/// </summary>
public static class TripJourneys
{
    /// <summary>Days between a declared arrival and a record that still count as the same trip (time zones, delays, rebooking).</summary>
    public const int NearDays = 3;

    public static IReadOnlyList<TripJourney> Build(IEnumerable<DeclaredTrip> trips, IEnumerable<TravelRecord> records)
    {
        ArgumentNullException.ThrowIfNull(trips);
        ArgumentNullException.ThrowIfNull(records);
        var journeys = trips.OrderBy(t => t.ArrivalDate).Select(t => new Journey(t.CheckId, t.ArrivalDate)).ToList();
        Journey? inside = null;
        foreach (var record in records.OrderBy(r => r.Kind == TravelKinds.Booked ? new DateTimeOffset(r.Day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : r.At))
        {
            Journey journey;
            if (record.Kind == TravelKinds.Left)
            {
                // An exit ends the stay that the latest entry began; without one, the latest trip that had begun by then.
                journey = inside ?? journeys.Where(j => j.Arrival <= record.Day).MaxBy(j => j.Arrival) ?? Add(record.Day);
                inside = null;
            }
            else if (record.Kind != TravelKinds.Booked && record.Kind != TravelKinds.Entered && inside is not null)
            {
                // While the traveller is in the country, an airline event is about the way out, unless a later trip is near it
                // (the exit of the earlier one was never recorded).
                journey = Nearest(record.Day) is { } near && near.Arrival > inside.Arrival ? near : inside;
            }
            else
            {
                journey = Nearest(record.Day) ?? Add(record.Day);
                if (record.Kind == TravelKinds.Entered)
                {
                    inside = journey;
                }
            }

            journey.Records.Add(record);
        }

        return journeys.OrderByDescending(j => j.Arrival).Select(j => new TripJourney(j.CheckId, j.Arrival, j.Records.OrderBy(r => r.At).ToList())).ToList();

        Journey? Nearest(DateOnly day) => journeys.Where(j => Distance(j, day) <= NearDays).MinBy(j => Distance(j, day));

        Journey Add(DateOnly day)
        {
            var journey = new Journey(null, day);
            journeys.Add(journey);
            return journey;
        }
    }

    private static int Distance(Journey journey, DateOnly day) => Math.Abs(journey.Arrival.DayNumber - day.DayNumber);

    private sealed record Journey(Guid? CheckId, DateOnly Arrival)
    {
        public List<TravelRecord> Records { get; } = [];
    }
}
