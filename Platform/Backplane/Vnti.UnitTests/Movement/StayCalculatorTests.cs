using Vnti.Core.Domain.Movement;
using Vnti.Core.Services.Movement;

namespace Vnti.UnitTests.Movement;

public sealed class StayCalculatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private static MovementPoint In(string id, int y, int m, int d, int hour = 10) => new(id, MovementDirection.Entry, new DateTimeOffset(y, m, d, hour, 0, 0, TimeSpan.Zero), "UTC");

    private static MovementPoint Out(string id, int y, int m, int d, int hour = 10) => new(id, MovementDirection.Exit, new DateTimeOffset(y, m, d, hour, 0, 0, TimeSpan.Zero), "UTC");

    [Fact]
    public void Closed_stay_within_limit_has_no_discrepancy()
    {
        var result = StayCalculator.Evaluate([In("e1", 2026, 11, 1), Out("x1", 2026, 11, 30)], [], [], 30, 0, new StayRules(), Now);

        Assert.Single(result.Stays);
        Assert.Equal(30, result.Stays[0].Days);
        Assert.Empty(result.Discrepancies);
    }

    [Fact]
    public void Closed_stay_over_limit_is_overstay_candidate_and_grace_or_extension_absorbs_it()
    {
        MovementPoint[] events = [In("e1", 2026, 11, 1), Out("x1", 2026, 12, 2)];

        var strict = StayCalculator.Evaluate(events, [], [], 30, 0, new StayRules(), Now);
        Assert.Equal(DiscrepancyKind.OverstayCandidate, Assert.Single(strict.Discrepancies).Kind);

        Assert.Empty(StayCalculator.Evaluate(events, [], [], 30, 0, new StayRules(GraceDays: 2), Now).Discrepancies);
        Assert.Empty(StayCalculator.Evaluate(events, [], [], 30, 2, new StayRules(), Now).Discrepancies);
    }

    [Fact]
    public void Nights_rule_counts_one_less_than_calendar_days()
    {
        MovementPoint[] events = [In("e1", 2026, 11, 1), Out("x1", 2026, 12, 1)];

        Assert.Equal(31, StayCalculator.Evaluate(events, [], [], 30, 0, new StayRules(), Now).Stays[0].Days);
        var nights = StayCalculator.Evaluate(events, [], [], 30, 0, new StayRules(StayCountingRules.Nights), Now);
        Assert.Equal(30, nights.Stays[0].Days);
        Assert.Empty(nights.Discrepancies);
    }

    [Fact]
    public void Open_stay_past_limit_is_exit_not_recorded_never_overstay()
    {
        var airline = new[] { new AirlinePoint("XY100", AirlineEventType.Departed, new DateTimeOffset(2026, 11, 20, 8, 0, 0, TimeSpan.Zero)) };
        var result = StayCalculator.Evaluate([In("e1", 2026, 10, 1)], [], airline, 30, 0, new StayRules(), Now);

        var d = Assert.Single(result.Discrepancies);
        Assert.Equal(DiscrepancyKind.ExitNotRecorded, d.Kind);
        Assert.Contains("XY100", d.Detail, StringComparison.Ordinal);
        Assert.Contains("not proof of exit", d.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_entries_in_a_row_flag_the_missing_exit()
    {
        var result = StayCalculator.Evaluate([In("e1", 2026, 11, 1), In("e2", 2026, 12, 10)], [], [], 30, 0, new StayRules(), Now);

        var d = Assert.Single(result.Discrepancies);
        Assert.Equal(DiscrepancyKind.ExitNotRecorded, d.Kind);
        Assert.Equal("e1", d.OccurrenceKey);
    }

    [Fact]
    public void Rolling_window_flags_cumulative_days()
    {
        MovementPoint[] events = [In("e1", 2026, 9, 1), Out("x1", 2026, 9, 30), In("e2", 2026, 11, 1), Out("x2", 2026, 11, 30)];
        var rules = new StayRules(MaxDaysInWindow: 45, WindowDays: 180);

        var result = StayCalculator.Evaluate(events, [], [], 30, 0, rules, Now);

        var d = Assert.Single(result.Discrepancies);
        Assert.Equal(DiscrepancyKind.OverstayCandidate, d.Kind);
        Assert.StartsWith("window:", d.OccurrenceKey, StringComparison.Ordinal);
    }

    [Fact]
    public void Booking_without_entry_is_expected_entry_not_observed_with_airline_hint()
    {
        var booking = new BookingPoint("PNR1", new DateOnly(2026, 12, 1), "XY200");
        var noShow = new AirlinePoint("XY200", AirlineEventType.NoShow, new DateTimeOffset(2026, 12, 1, 6, 0, 0, TimeSpan.Zero));

        var result = StayCalculator.Evaluate([], [booking], [noShow], 30, 0, new StayRules(), Now);
        var d = Assert.Single(result.Discrepancies);
        Assert.Equal(DiscrepancyKind.ExpectedEntryNotObserved, d.Kind);
        Assert.Contains("NoShow", d.Detail, StringComparison.Ordinal);

        Assert.Empty(StayCalculator.Evaluate([In("e1", 2026, 12, 2)], [booking], [], 30, 0, new StayRules(), Now).Discrepancies);
    }

    [Fact]
    public void Local_date_uses_source_time_zone()
    {
        // 02:00 UTC on 1 December is still 30 November in Trinidad and Tobago (UTC-4, no daylight saving).
        var late = new MovementPoint("e1", MovementDirection.Entry, new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero), "America/Port_of_Spain");
        Assert.Equal(new DateOnly(2026, 11, 30), StayCalculator.LocalDate(late));
    }

    [Fact]
    public void Invalid_rules_are_rejected()
    {
        Assert.NotEmpty(new StayRules("weeks").Validate());
        Assert.NotEmpty(new StayRules(MaxDaysInWindow: 90).Validate());
        Assert.NotEmpty(new StayRules(MaxDaysInWindow: 200, WindowDays: 180).Validate());
        Assert.Empty(new StayRules(MaxDaysInWindow: 90, WindowDays: 180).Validate());
    }
}
