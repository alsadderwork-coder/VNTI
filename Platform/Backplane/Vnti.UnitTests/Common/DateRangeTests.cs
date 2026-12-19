using Vnti.Core.Services;
using Vnti.Core.Services.Common;

namespace Vnti.UnitTests.Common;

/// <summary>OP item 1 (BRD-002 BR-GOV-04): the range rules and the country's local day.</summary>
public sealed class DateRangeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 2, 0, 0, TimeSpan.Zero);

    [Fact]
    public void No_dates_means_no_filter() => Assert.Null(DateRange.Parse(null, " ", TimeZoneInfo.Utc, Now));

    [Theory]
    [InlineData("2026-12-10", null, "date-range-incomplete")]
    [InlineData("2026-12-20", "2026-12-20", "date-from-future")]
    [InlineData("2026-12-10", "2026-12-20", "date-to-future")]
    [InlineData("2026-12-18", "2026-12-10", "date-range-reversed")]
    [InlineData("2025-12-18", "2026-12-19", "date-range-too-long")]
    [InlineData("19/12/2026", "2026-12-19", "date-from-invalid")]
    public void A_bad_range_is_refused(string? from, string? to, string code)
    {
        var problem = Assert.Throws<ServiceProblemException>(() => DateRange.Parse(from, to, TimeZoneInfo.Utc, Now));
        Assert.Equal(ProblemKind.Invalid, problem.Kind);
        Assert.Equal(code, problem.Code);
    }

    [Fact]
    public void One_year_is_allowed_and_To_is_inclusive()
    {
        var range = DateRange.Parse("2025-12-20", "2026-12-19", TimeZoneInfo.Utc, Now)!;
        Assert.Equal(new DateTimeOffset(2025, 12, 20, 0, 0, 0, TimeSpan.Zero), range.From);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero), range.To);
    }

    [Fact]
    public void Days_are_the_country_local_days()
    {
        // 02:00 UTC on 19 December is still 18 December in Port of Spain (UTC-4): 19 December is in the future there.
        var zone = DateRange.Zone("America/Port_of_Spain");
        Assert.Equal("date-to-future", Assert.Throws<ServiceProblemException>(() => DateRange.Parse("2026-12-18", "2026-12-19", zone, Now)).Code);
        var range = DateRange.Parse("2026-12-18", "2026-12-18", zone, Now)!;
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 4, 0, 0, TimeSpan.Zero), range.From);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 4, 0, 0, TimeSpan.Zero), range.To);
    }
}
