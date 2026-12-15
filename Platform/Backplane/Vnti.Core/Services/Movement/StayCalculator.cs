using Vnti.Core.Domain.Movement;

namespace Vnti.Core.Services.Movement;

/// <summary>Destination-specific stay counting (FR-MOV-009). Defaults: calendar days, no grace, no rolling window.</summary>
public sealed record StayRules(string CountingRule = StayCountingRules.CalendarDays, int GraceDays = 0, int? MaxDaysInWindow = null, int? WindowDays = null)
{
    public IEnumerable<string> Validate()
    {
        if (CountingRule is not (StayCountingRules.CalendarDays or StayCountingRules.Nights))
        {
            yield return "stay.countingRule must be calendarDays or nights";
        }

        if (GraceDays is < 0 or > 30)
        {
            yield return "stay.graceDays must be between 0 and 30";
        }

        if ((MaxDaysInWindow is null) != (WindowDays is null) || MaxDaysInWindow < 1 || WindowDays < 1 || MaxDaysInWindow > WindowDays)
        {
            yield return "stay.maxDaysInWindow and stay.windowDays go together, and the maximum cannot exceed the window";
        }
    }
}

public static class StayCountingRules
{
    /// <summary>Entry day and exit day both count.</summary>
    public const string CalendarDays = "calendarDays";

    /// <summary>Nights spent: exit date minus entry date.</summary>
    public const string Nights = "nights";
}

public sealed record MovementPoint(string EventId, MovementDirection Direction, DateTimeOffset EventTime, string SourceTimeZone);

public sealed record BookingPoint(string RecordId, DateOnly ExpectedArrival, string? InboundFlight);

public sealed record AirlinePoint(string Flight, AirlineEventType EventType, DateTimeOffset EventTime);

public sealed record Stay(string EntryEventId, string? ExitEventId, DateOnly EntryDate, DateOnly? ExitDate, int Days, bool Open);

public sealed record DiscrepancyCandidate(DiscrepancyKind Kind, string OccurrenceKey, string Detail);

public sealed record ComplianceResult(IReadOnlyList<Stay> Stays, IReadOnlyList<DiscrepancyCandidate> Discrepancies, int PermittedDaysPerStay);

/// <summary>
/// Reconciles expected and actual movement and counts stays (FR-MOV-008..010). Only authoritative
/// border events count; bookings and airline events only explain discrepancies. Dates are taken in
/// the source's time zone. Missing exit data gives ExitNotRecorded, never an overstay.
/// </summary>
public static class StayCalculator
{
    private const int ArrivalToleranceDays = 2;

    public static ComplianceResult Evaluate(
        IReadOnlyList<MovementPoint> events,
        IReadOnlyList<BookingPoint> bookings,
        IReadOnlyList<AirlinePoint> airline,
        int maxStayDays,
        int extensionDays,
        StayRules rules,
        DateTimeOffset now,
        int? maxEntries = null)
    {
        var permitted = maxStayDays + extensionDays;
        var limit = permitted + rules.GraceDays;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var ordered = events.OrderBy(e => e.EventTime).ToList();
        var stays = new List<Stay>();
        var discrepancies = new List<DiscrepancyCandidate>();

        MovementPoint? openEntry = null;
        foreach (var e in ordered)
        {
            if (e.Direction == MovementDirection.Entry)
            {
                if (openEntry is not null)
                {
                    // Two entries in a row: the exit between them is missing. The first stay's length is unknown.
                    stays.Add(new Stay(openEntry.EventId, null, LocalDate(openEntry), null, 0, Open: true));
                    discrepancies.Add(new(DiscrepancyKind.ExitNotRecorded, openEntry.EventId, $"entry on {LocalDate(openEntry):yyyy-MM-dd} is followed by another entry on {LocalDate(e):yyyy-MM-dd} with no exit recorded between them"));
                }

                openEntry = e;
            }
            else if (openEntry is not null)
            {
                var entryDate = LocalDate(openEntry);
                var exitDate = LocalDate(e);
                var days = Count(entryDate, exitDate, rules);
                stays.Add(new Stay(openEntry.EventId, e.EventId, entryDate, exitDate, days, Open: false));
                if (days > limit)
                {
                    discrepancies.Add(new(DiscrepancyKind.OverstayCandidate, openEntry.EventId, $"stay from {entryDate:yyyy-MM-dd} to {exitDate:yyyy-MM-dd} counts {days} days; permitted {permitted} plus {rules.GraceDays} grace"));
                }

                openEntry = null;
            }
        }

        if (openEntry is not null)
        {
            var entryDate = LocalDate(openEntry);
            var days = Count(entryDate, today, rules);
            stays.Add(new Stay(openEntry.EventId, null, entryDate, null, days, Open: true));
            if (days > limit)
            {
                var departed = airline.Where(a => a.EventType == AirlineEventType.Departed && a.EventTime > openEntry.EventTime).OrderBy(a => a.EventTime).FirstOrDefault();
                var hint = departed is null ? string.Empty : $"; an airline reported departure on flight {departed.Flight} on {departed.EventTime:yyyy-MM-dd} (not proof of exit)";
                discrepancies.Add(new(DiscrepancyKind.ExitNotRecorded, openEntry.EventId, $"entered on {entryDate:yyyy-MM-dd} and no exit is recorded after {days} days; permitted {permitted} plus {rules.GraceDays} grace{hint}"));
            }
        }

        // ADR-040: each entry beyond the limit is its own discrepancy, keyed by the entry event.
        if (maxEntries is { } allowed)
        {
            foreach (var extra in ordered.Where(e => e.Direction == MovementDirection.Entry).Skip(allowed))
            {
                discrepancies.Add(new(DiscrepancyKind.EntryLimitExceeded, extra.EventId, $"entry on {LocalDate(extra):yyyy-MM-dd} is beyond the {allowed} {(allowed == 1 ? "entry" : "entries")} the authorisation allows"));
            }
        }

        if (rules.MaxDaysInWindow is { } windowMax && rules.WindowDays is { } window)
        {
            var from = today.AddDays(-window + 1);
            var used = stays.Where(s => !(s.Open && s.Days == 0)).Sum(s =>
            {
                var start = s.EntryDate < from ? from : s.EntryDate;
                var end = s.ExitDate ?? today;
                return end < start ? 0 : Count(start, end, rules);
            });
            if (used > windowMax + rules.GraceDays)
            {
                discrepancies.Add(new(DiscrepancyKind.OverstayCandidate, $"window:{today:yyyy-MM-dd}", $"{used} days in the {window} days to {today:yyyy-MM-dd}; the rule allows {windowMax}"));
            }
        }

        foreach (var booking in bookings)
        {
            if (today.DayNumber - booking.ExpectedArrival.DayNumber <= ArrivalToleranceDays)
            {
                continue;
            }

            var matched = ordered.Any(e => e.Direction == MovementDirection.Entry && Math.Abs(LocalDate(e).DayNumber - booking.ExpectedArrival.DayNumber) <= ArrivalToleranceDays);
            if (!matched)
            {
                var noShow = airline.FirstOrDefault(a => a.Flight == booking.InboundFlight && a.EventType is AirlineEventType.NoShow or AirlineEventType.Cancelled);
                var hint = noShow is null ? string.Empty : $"; the airline reported {noShow.EventType} on {noShow.Flight}";
                discrepancies.Add(new(DiscrepancyKind.ExpectedEntryNotObserved, booking.RecordId, $"a booking expected arrival on {booking.ExpectedArrival:yyyy-MM-dd} and no entry is recorded within {ArrivalToleranceDays} days{hint}"));
            }
        }

        return new ComplianceResult(stays, discrepancies, permitted);
    }

    public static DateOnly LocalDate(MovementPoint e)
    {
        var zone = TimeZoneInfo.Utc;
        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById(e.SourceTimeZone);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            zone = TimeZoneInfo.Utc;
        }

        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(e.EventTime, zone).DateTime);
    }

    private static int Count(DateOnly from, DateOnly to, StayRules rules) =>
        rules.CountingRule == StayCountingRules.Nights ? to.DayNumber - from.DayNumber : to.DayNumber - from.DayNumber + 1;
}
