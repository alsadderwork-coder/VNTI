using System.Linq.Expressions;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services;
using Vnti.Core.Services.Security;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Applications;

/// <summary>ADR-095: the two kinds of cases of a country, each with its own list and permissions.</summary>
public static class CaseKinds
{
    /// <summary>The country's own citizens: does this country stand behind them?</summary>
    public const string Citizens = "citizens";

    /// <summary>Everyone else, also a citizen of a non-member whose first approver is this country.</summary>
    public const string Foreign = "foreign";
}

/// <summary>
/// ADR-095: which kinds of cases the signed-in person may see and decide. One instance per request, set from the token by
/// the permission check; work without a person (jobs, messages of other countries) is not limited. Every list, search and
/// claim asks it, and <c>CaseScoped</c> asks it for every address that names an application.
/// </summary>
public sealed class CaseAccess(NodeSettings node)
{
    private Func<string, bool>? person;
    private bool limited;
    private bool readCitizens = true;
    private bool readForeign = true;
    private bool decideCitizens = true;
    private bool decideForeign = true;

    /// <summary>The nationality (ICAO code) of this country's own citizens.</summary>
    public string Own { get; } = IsoCountries.IssuingStateOf(node.CountryValue) ?? node.CountryValue;

    public bool SeesAll => readCitizens && readForeign;

    public void LimitTo(Func<string, bool> holds)
    {
        ArgumentNullException.ThrowIfNull(holds);
        limited = true;
        person = holds;
        readCitizens = holds(Permissions.CitizensRead);
        readForeign = holds(Permissions.ApplicationsRead);
        decideCitizens = holds(Permissions.CitizensDecide);
        decideForeign = holds(Permissions.ApplicationsDecide);
    }

    /// <summary>Whether the person holds a permission; work without a person holds every one.</summary>
    public bool Holds(string permission) => person?.Invoke(permission) ?? true;

    public bool IsCitizen(string nationality) => string.Equals(nationality, Own, StringComparison.OrdinalIgnoreCase);

    public string KindOf(string nationality) => IsCitizen(nationality) ? CaseKinds.Citizens : CaseKinds.Foreign;

    public bool MaySee(string nationality) => IsCitizen(nationality) ? readCitizens : readForeign;

    public bool MayDecide(string nationality) => IsCitizen(nationality) ? decideCitizens : decideForeign;

    /// <summary>The permission that decides a case of this nationality.</summary>
    public string DecidePermissionOf(string nationality) => IsCitizen(nationality) ? Permissions.CitizensDecide : Permissions.ApplicationsDecide;

    public string ReadPermissionOf(string nationality) => IsCitizen(nationality) ? Permissions.CitizensRead : Permissions.ApplicationsRead;

    /// <summary>Only the cases the person may see, and only one kind of them when <paramref name="kind"/> names it.</summary>
    public IQueryable<DestinationApplication> Visible(IQueryable<DestinationApplication> query, string? kind = null) =>
        Filter(kind, readCitizens, readForeign) is { } filter ? query.Where(filter) : query;

    /// <summary>
    /// The report's figures: a person who works on one kind counts only that kind; one who works on no case (an administrator)
    /// gets the country's totals, which name nobody.
    /// </summary>
    public IQueryable<DestinationApplication> Counted(IQueryable<DestinationApplication> query) => readCitizens == readForeign ? query : Visible(query);

    public bool CountsAll => readCitizens == readForeign;

    /// <summary>The kinds the person may decide, for "Claim next"; empty when none.</summary>
    public IReadOnlyList<string> Decidable(string? kind = null) =>
        [.. new[] { (CaseKinds.Citizens, decideCitizens), (CaseKinds.Foreign, decideForeign) }.Where(k => k.Item2 && (kind is null || kind == k.Item1)).Select(k => k.Item1)];

    public IQueryable<DestinationApplication> DecidableOf(IQueryable<DestinationApplication> query, string? kind = null) =>
        Filter(kind, decideCitizens, decideForeign) is { } filter ? query.Where(filter) : query;

    /// <summary>A case of a kind the person may not see answers as if it did not exist; one they may only read is refused.</summary>
    public void Require(string nationality, bool decide = false)
    {
        if (!limited)
        {
            return;
        }

        if (!MaySee(nationality))
        {
            throw ServiceProblemException.NotFound("application");
        }

        if (decide && !MayDecide(nationality))
        {
            throw ServiceProblemException.Forbidden("case-kind", IsCitizen(nationality) ? "you may read the cases of this country's citizens but not decide them" : "you may read the cases of foreign applicants but not decide them");
        }
    }

    public static string? CheckKind(string? kind) => string.IsNullOrWhiteSpace(kind) ? null
        : kind is CaseKinds.Citizens or CaseKinds.Foreign ? kind
        : throw ServiceProblemException.Invalid("kind-unknown", $"kind is {CaseKinds.Citizens} or {CaseKinds.Foreign}");

    private Expression<Func<DestinationApplication, bool>>? Filter(string? kind, bool citizens, bool foreign)
    {
        citizens = citizens && kind is not CaseKinds.Foreign;
        foreign = foreign && kind is not CaseKinds.Citizens;
        var own = Own;
        return (citizens, foreign) switch
        {
            (true, true) => null,
            (true, false) => a => a.Nationality == own,
            (false, true) => a => a.Nationality != own,
            _ => _ => false,
        };
    }
}
