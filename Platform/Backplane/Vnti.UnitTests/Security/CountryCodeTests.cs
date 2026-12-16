using Vnti.Core.Domain.Common;

namespace Vnti.UnitTests.Security;

public sealed class CountryCodeTests
{
    [Theory]
    [InlineData("JM", "JM")]
    [InlineData("tt", "TT")]
    public void Parses_two_letters_to_upper_case(string input, string expected) =>
        Assert.Equal(expected, CountryCode.Parse(input).Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("S")]
    [InlineData("JAM")]
    [InlineData("S1")]
    [InlineData("S'")]
    [InlineData("ÄE")]
    public void Rejects_anything_else(string? input) => Assert.False(CountryCode.TryParse(input, out _));
}
