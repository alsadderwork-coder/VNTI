using Vnti.Core.Domain.Assessments;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Providers;

namespace Vnti.UnitTests.Assessments;

public sealed class ScreeningAggregationTests
{
    private static readonly ScreeningSourceStatus Sanctions = new("sanctions", ScreeningSourceKind.Official, "v1", true);
    private static readonly ScreeningSourceStatus Pep = new("pep", ScreeningSourceKind.Commercial, "v9", true);

    [Fact]
    public void No_hits_from_available_official_sources_is_clear()
    {
        var result = ScreeningAggregation.Combine([Sanctions, Pep], [], "ref");
        Assert.Equal(CheckStatus.Completed, result.Status);
        Assert.Equal(CheckResultCodes.Clear, result.ResultCode);
    }

    [Fact]
    public void An_unavailable_official_source_is_never_clear()
    {
        var result = ScreeningAggregation.Combine([Sanctions with { Available = false }, Pep], [], "ref");
        Assert.Equal(CheckStatus.Unavailable, result.Status);
        Assert.Equal(CheckResultCodes.Unavailable, result.ResultCode);
    }

    [Fact]
    public void Commercial_data_alone_cannot_stand_in_for_official_sources()
    {
        Assert.Equal(CheckStatus.Unavailable, ScreeningAggregation.Combine([Pep], [], "ref").Status);
    }

    [Fact]
    public void A_commercial_match_is_only_a_possible_match()
    {
        var hit = new ScreeningHitData("pep", ScreeningSourceKind.Commercial, "v9", ScreeningAggregation.HitMatch, 0.95m, "name");
        Assert.Equal(CheckResultCodes.PossibleMatch, ScreeningAggregation.Combine([Sanctions, Pep], [hit], "ref").ResultCode);
    }

    [Fact]
    public void An_official_match_is_a_match()
    {
        var hit = new ScreeningHitData("sanctions", ScreeningSourceKind.Official, "v1", ScreeningAggregation.HitMatch, 0.97m, "name");
        Assert.Equal(CheckResultCodes.Match, ScreeningAggregation.Combine([Sanctions, Pep], [hit], "ref").ResultCode);
    }
}
