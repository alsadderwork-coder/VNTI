using System.Globalization;
using Vnti.Core.Services.Movement;

namespace Vnti.Core.Services.Common;

/// <summary>
/// OP item 1 (BRD-002 BR-GOV-04): the From/To range of a search or list page. Dates are the country's local days
/// (yyyy-mm-dd, To inclusive); an ISO instant is also taken from older callers. From may not be after To, neither may be
/// after today, both are needed once one is given, and the span is at most one year. The API refuses a bad range with
/// 400, so a hand-edited address cannot bypass the page's checks.
/// </summary>
/// <param name="From">Start instant (inclusive).</param>
/// <param name="To">End instant (exclusive): the start of the day after the last day.</param>
public sealed record DateRange(DateTimeOffset From, DateTimeOffset To)
{
    public const int DefaultDays = 30;
    public const int MaxDays = 366;

    /// <returns>The range, or null when neither end is given (no date filter).</returns>
    public static DateRange? Parse(string? from, string? to, TimeZoneInfo zone, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(from) && string.IsNullOrWhiteSpace(to))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to))
        {
            throw ServiceProblemException.Invalid("date-range-incomplete", "give both From and To, or neither");
        }

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var (start, startDay) = Read(from, zone, "from", end: false);
        var (end, endDay) = Read(to, zone, "to", end: true);
        if (startDay > today)
        {
            throw ServiceProblemException.Invalid("date-from-future", "From cannot be after today");
        }

        if (endDay > today)
        {
            throw ServiceProblemException.Invalid("date-to-future", "To cannot be after today");
        }

        if (startDay > endDay)
        {
            throw ServiceProblemException.Invalid("date-range-reversed", "From cannot be after To");
        }

        if (endDay.DayNumber - startDay.DayNumber + 1 > MaxDays)
        {
            throw ServiceProblemException.Invalid("date-range-too-long", "the range is at most one year");
        }

        return new DateRange(start, end);
    }

    /// <summary>
    /// ADR-093: the arrival days of the Trips page: days before and after today, at most one year in one search, today to one
    /// month ahead when neither end is given.
    /// </summary>
    public static (DateOnly From, DateOnly To) Arrivals(string? from, string? to, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(from) && string.IsNullOrWhiteSpace(to))
        {
            return (today, today.AddMonths(1));
        }

        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to))
        {
            throw ServiceProblemException.Invalid("date-range-incomplete", "give both From and To, or neither");
        }

        var (_, start) = Read(from, TimeZoneInfo.Utc, "from", end: false);
        var (_, last) = Read(to, TimeZoneInfo.Utc, "to", end: true);
        return start > last ? throw ServiceProblemException.Invalid("date-range-reversed", "From cannot be after To")
            : last.DayNumber - start.DayNumber + 1 > MaxDays ? throw ServiceProblemException.Invalid("date-range-too-long", "the range is at most one year")
            : (start, last);
    }

    /// <summary>The page default: the last 30 local days, today included.</summary>
    public static (DateOnly From, DateOnly To) DefaultDaysFor(TimeZoneInfo zone, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        return (today.AddDays(-(DefaultDays - 1)), today);
    }

    /// <summary>The country's zone from its settings (IANA name); UTC when unset or unknown on this host.</summary>
    public static TimeZoneInfo Zone(string? name) =>
        string.IsNullOrWhiteSpace(name) ? TimeZoneInfo.Utc : SourceTimeZones.Find(name) ?? TimeZoneInfo.Utc;

    public bool Contains(DateTimeOffset instant) => instant >= From && instant < To;

    private static (DateTimeOffset Instant, DateOnly Day) Read(string value, TimeZoneInfo zone, string name, bool end)
    {
        value = value.Trim();
        if (value.Length == 10 && DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            var local = (end ? day.AddDays(1) : day).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
            return (new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime(), day);
        }

        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var instant))
        {
            // An instant (older callers): an exclusive end names the start of the day after the last one.
            var local = TimeZoneInfo.ConvertTime(end ? instant.AddTicks(-1) : instant, zone);
            return (instant.ToUniversalTime(), DateOnly.FromDateTime(local.DateTime));
        }

        throw ServiceProblemException.Invalid($"date-{name}-invalid", $"{name} must be a date like 2026-12-19");
    }
}
