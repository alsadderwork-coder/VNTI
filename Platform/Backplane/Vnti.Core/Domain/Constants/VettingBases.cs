using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Constants;

/// <summary>Why a home service vets a traveller (ADR-030/031).</summary>
public static class VettingBases
{
    /// <summary>The traveller is a national of the home service's country.</summary>
    public const string Home = "home";

    /// <summary>A national of a non-member country who chose the member country they visited last (no proof asked).</summary>
    public const string Visited = "visited";

    /// <summary>
    /// ADR-034: a national of a non-member country who has never visited a member and declared that this country is their
    /// first. No home or earlier-visit vetting stands behind them; destinations verify them in their own workflow.
    /// </summary>
    public const string FirstVisit = "firstVisit";

    /// <summary>
    /// ADR-061: a national of a non-member country who holds a residence permit from this member country, checked
    /// against the country's residence permit register. The residency country decides first.
    /// </summary>
    public const string Resident = "resident";

    /// <summary>ADR-061 decision 4: citizens and residents are verified; the others stay partially verified until a member confirms them in person.</summary>
    public static bool IsVerified(string? basis) => basis is Home or Resident;
}

/// <summary>ADR-061 decision 4: the internal verification level a home service sends with every application.</summary>
public static class VerificationLevels
{
    public const string Verified = "verified";
    public const string PartiallyVerified = "partiallyVerified";
}
