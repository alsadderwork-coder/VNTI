namespace Vnti.Wallet.App.Services;

/// <summary>A member country a traveller can keep the profile with (ADR-051 decision 1).</summary>
internal sealed record Member(string Country, string Nationality, bool HostsOthers);

/// <summary>
/// The member countries as they publish themselves (ADR-079): full members with a nationality of their own whose service
/// this build can reach. Before an answer, or without a connection, every country this build knows is offered; the
/// country's service decides when the account is made.
/// </summary>
internal static class MemberDirectory
{
    private static readonly IReadOnlyList<Member> BuiltIn = [.. AppSettings.Members.Select(m => new Member(m.Country, Countries.Find(m.Country)!.Alpha3, HostsOthers: true))];
    private static IReadOnlyList<Member>? _published;

    public static IReadOnlyList<Member> Current => Named(_published ?? BuiltIn);

    /// <summary>Asks the service for the published list; false when there was no answer and the known list stays.</summary>
    public static async Task<bool> RefreshAsync(HomeApi api)
    {
        try
        {
            Take(await api.CountryProfilesAsync(CancellationToken.None, quiet: true));
            return _published is not null;
        }
        catch (Exception e) when (e is HttpRequestException or HomeException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return false;
        }
    }

    public static void Take(IEnumerable<CountryProfileView> profiles)
    {
        var known = AppSettings.Members.Select(m => m.Country).ToHashSet();
        List<Member> members = [.. profiles.Where(p => p is { Participation: "full", NationalityCode: not null } && known.Contains(p.Country)).Select(p => new Member(p.Country, p.NationalityCode!, p.AcceptsNonMemberNationals != false))];
        if (members.Count > 0)
        {
            _published = members;
        }
    }

    /// <summary>In the order of the names in the traveller's language.</summary>
    private static IReadOnlyList<Member> Named(IEnumerable<Member> members) => [.. members.OrderBy(m => Countries.Name(m.Country), Countries.ByName)];
}
