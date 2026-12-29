using Vnti.Wallet.Core.Traveller;

namespace Vnti.UnitTests.Wallet;

/// <summary>Where the app says to hold the passport (ADR-083).</summary>
public class AntennaSpotTests
{
    [Theory]
    [InlineData(20, "top")]
    [InlineData(80, "middle")]
    [InlineData(140, "bottom")]
    public void The_antenna_is_placed_as_the_phone_reports_it(int y, string part)
    {
        var spot = AntennaSpot.Of(80, 160, [(40, y)]);
        Assert.True(spot.Known);
        Assert.Equal(0.5, spot.X);
        Assert.Equal(part, spot.Part);
    }

    [Fact]
    public void A_phone_that_does_not_say_gets_the_middle_of_the_back()
    {
        Assert.Equal(AntennaSpot.Usual, AntennaSpot.Of(80, 160, null));
        Assert.Equal(AntennaSpot.Usual, AntennaSpot.Of(0, 0, [(40, 20)]));
        Assert.Equal(AntennaSpot.Usual, AntennaSpot.Of(80, 160, [(0, 0), (200, 20)]));
        Assert.Equal("middle", AntennaSpot.Usual.Part);
        Assert.False(AntennaSpot.Usual.Known);
    }
}
