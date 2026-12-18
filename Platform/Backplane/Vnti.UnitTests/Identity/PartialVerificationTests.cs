using Vnti.Core.Domain.Constants;
using Vnti.Core.Services.Identity;
using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Identity;

/// <summary>ADR-061 decisions 4 to 6: who counts as partially verified, and for which country.</summary>
public sealed class PartialVerificationTests
{
    private static readonly DateTimeOffset On = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(VettingBases.Home, VerificationLevels.Verified)]
    [InlineData(VettingBases.Resident, VerificationLevels.Verified)]
    [InlineData(VettingBases.Visited, VerificationLevels.PartiallyVerified)]
    [InlineData(VettingBases.FirstVisit, VerificationLevels.PartiallyVerified)]
    public void Citizens_and_residents_are_verified_everyone_else_partially(string basis, string level) =>
        Assert.Equal(level, PartialVerification.LevelOf(basis));

    [Fact]
    public void A_confirmation_counts_for_its_own_country_always_and_for_others_only_if_they_trust_it()
    {
        IReadOnlyList<InPersonConfirmationV1> confirmations = [new("JM", On)];
        Assert.False(PartialVerification.IsPartialFor(VerificationLevels.PartiallyVerified, confirmations, "JM", trustsOthers: false));
        Assert.False(PartialVerification.IsPartialFor(VerificationLevels.PartiallyVerified, confirmations, "TT", trustsOthers: true));
        Assert.True(PartialVerification.IsPartialFor(VerificationLevels.PartiallyVerified, confirmations, "TT", trustsOthers: false));
        Assert.True(PartialVerification.IsPartialFor(VerificationLevels.PartiallyVerified, [], "TT", trustsOthers: true));
        Assert.False(PartialVerification.IsPartialFor(VerificationLevels.Verified, [], "TT", trustsOthers: false));
    }

    [Fact]
    public void A_package_from_an_older_home_service_is_partial_only_for_a_first_visit()
    {
        var visited = new ApplicantData("A", "B", new DateOnly(1990, 1, 1), "KEN", VettingBasis: VettingBases.Visited);
        var first = visited with { VettingBasis = VettingBases.FirstVisit };
        Assert.Equal(VerificationLevels.Verified, PartialVerification.LevelOf(visited));
        Assert.Equal(VerificationLevels.PartiallyVerified, PartialVerification.LevelOf(first));
        Assert.Equal(VerificationLevels.PartiallyVerified, PartialVerification.LevelOf(visited with { Verification = VerificationLevels.PartiallyVerified }));
    }
}
