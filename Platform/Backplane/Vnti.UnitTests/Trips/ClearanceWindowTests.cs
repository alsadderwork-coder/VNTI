using Vnti.Infra.Services.Trips;

namespace Vnti.UnitTests.Trips;

public sealed class ClearanceWindowTests
{
    [Theory]
    [InlineData(168, "7 days")]
    [InlineData(48, "2 days")]
    [InlineData(24, "24 hours")]
    [InlineData(36, "36 hours")]
    public void The_window_is_said_in_days_when_it_is_whole_days(int hours, string text) => Assert.Equal(text, SvcTrips.WindowText(hours));
}
