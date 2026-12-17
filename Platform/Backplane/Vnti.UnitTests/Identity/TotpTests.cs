using Vnti.Infra.Security;

namespace Vnti.UnitTests.Identity;

/// <summary>ADR-047: one-time codes of integration clients, against the published values of RFC 6238 appendix B (last six digits).</summary>
public sealed class TotpTests
{
    /// <summary>The RFC's SHA-1 test key "12345678901234567890" in Base32.</summary>
    private const string RfcKey = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_111_111_111);

    [Theory]
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1111111111L, "050471")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    [InlineData(20000000000L, "353130")]
    public void Codes_match_the_rfc(long unixSeconds, string code) =>
        Assert.Equal(code, Totp.CodeAt(RfcKey, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(unixSeconds))));

    [Theory]
    [InlineData(-2, false)]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void One_step_of_clock_drift_is_accepted(int drift, bool accepted)
    {
        var step = Totp.StepAt(Now) + drift;
        Assert.Equal(accepted ? step : null, Totp.Match(RfcKey, Totp.CodeAt(RfcKey, step), Now, null));
    }

    [Fact]
    public void A_code_works_once_and_older_codes_stop_with_it()
    {
        var step = Totp.StepAt(Now);
        Assert.Null(Totp.Match(RfcKey, Totp.CodeAt(RfcKey, step), Now, step));
        Assert.Null(Totp.Match(RfcKey, Totp.CodeAt(RfcKey, step - 1), Now, step));
        Assert.Equal(step + 1, Totp.Match(RfcKey, Totp.CodeAt(RfcKey, step + 1), Now, step));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("05047a")]
    [InlineData("٠٥٠٤٧١")]
    public void Anything_but_six_digits_is_refused(string? code) => Assert.Null(Totp.Match(RfcKey, code, Now, null));

    [Fact]
    public void A_new_key_is_usable_and_different_each_time()
    {
        var key = Totp.NewKey();
        Assert.Equal(32, key.Length);
        Assert.True(Totp.IsKey(key));
        Assert.NotEqual(key, Totp.NewKey());
        Assert.Equal(Totp.CodeAt(key, 1), Totp.CodeAt(key.ToLowerInvariant().Insert(4, " "), 1));
        Assert.False(Totp.IsKey("too-short"));
        Assert.False(Totp.IsKey("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQ018"));
    }
}
