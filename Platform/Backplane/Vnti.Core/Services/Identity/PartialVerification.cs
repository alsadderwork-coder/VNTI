using Vnti.Core.Domain.Constants;
using Vnti.Core.Services.Messaging;

namespace Vnti.Core.Services.Identity;

/// <summary>
/// ADR-061 decisions 4 to 6: whether a traveller counts as partially verified for one country. Citizens and residents
/// are verified. Everyone else is partially verified for a country until that country's border confirmed them in
/// person, or another member's border did and the country trusts other members' confirmations. Nothing here is a
/// network-wide status: the same traveller can be partially verified for one country and not for another.
/// </summary>
public static class PartialVerification
{
    /// <summary>The level a home service sends for a vetting basis.</summary>
    public static string LevelOf(string? basis) => VettingBases.IsVerified(basis) ? VerificationLevels.Verified : VerificationLevels.PartiallyVerified;

    /// <summary>
    /// The level a package states. A home service older than ADR-061 sends none: then only a first-time visitor counts
    /// as partially verified, as ADR-034 had it.
    /// </summary>
    public static string LevelOf(ApplicantData applicant, IEnumerable<EvidenceSummary>? evidence = null)
    {
        ArgumentNullException.ThrowIfNull(applicant);
        if (applicant.Verification is VerificationLevels.Verified or VerificationLevels.PartiallyVerified)
        {
            return applicant.Verification;
        }

        var firstVisit = applicant.VettingBasis == VettingBases.FirstVisit || (evidence?.Any(e => e.VettingBasis == VettingBases.FirstVisit) ?? false);
        return firstVisit ? VerificationLevels.PartiallyVerified : VerificationLevels.Verified;
    }

    /// <summary>Whether a confirmation recorded for the traveller counts for <paramref name="country"/>.</summary>
    public static InPersonConfirmationV1? ConfirmationFor(IEnumerable<InPersonConfirmationV1>? confirmations, string country, bool trustsOthers)
    {
        var list = confirmations?.ToList() ?? [];
        return list.FirstOrDefault(c => string.Equals(c.Country, country, StringComparison.OrdinalIgnoreCase))
            ?? (trustsOthers ? list.OrderBy(c => c.ConfirmedAt).FirstOrDefault() : null);
    }

    /// <summary>Partially verified for <paramref name="country"/>: the level says so and no confirmation that country accepts exists.</summary>
    public static bool IsPartialFor(string level, IEnumerable<InPersonConfirmationV1>? confirmations, string country, bool trustsOthers) =>
        level == VerificationLevels.PartiallyVerified && ConfirmationFor(confirmations, country, trustsOthers) is null;

    /// <summary>Partially verified for <paramref name="country"/>, from what the package carries.</summary>
    public static bool IsPartialFor(ApplicantData applicant, IEnumerable<EvidenceSummary>? evidence, string country, bool trustsOthers) =>
        IsPartialFor(LevelOf(applicant, evidence), applicant.Confirmations, country, trustsOthers);
}
