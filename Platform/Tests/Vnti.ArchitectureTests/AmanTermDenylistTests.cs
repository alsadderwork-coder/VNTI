using System.Reflection;
using System.Text.RegularExpressions;

namespace Vnti.ArchitectureTests;

/// <summary>aman-vnti-boundary.md B6: AMAN border-operations concepts do not enter the VNTI domain model.</summary>
public sealed partial class AmanTermDenylistTests
{
    private static readonly string[] Denylist =
        ["port", "terminal", "gate", "egate", "desk", "shift", "zone", "station", "transaction", "conveyance", "god", "sendtosecurity"];

    [Fact]
    public void Domain_types_and_members_use_no_aman_operations_terms()
    {
        var domain = typeof(Vnti.Core.Domain.Common.CountryCode).Assembly;
        var names = domain.GetTypes()
            .Where(t => t.Namespace?.StartsWith("Vnti.Core.Domain", StringComparison.Ordinal) == true)
            .SelectMany(t => new[] { t.Name }.Concat(t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Select(m => m.Name)));

        var offenders = names
            .Select(name => (Name: name, Words: Words(name)))
            .Where(x => x.Words.Any(w => Denylist.Contains(w)) || Denylist.Contains(string.Concat(x.Words)))
            .Select(x => x.Name)
            .Distinct()
            .ToList();

        Assert.Empty(offenders);
    }

    [Theory]
    [InlineData("PortOfEntry", true)]
    [InlineData("ReportType", false)]
    [InlineData("SupportCase", false)]
    [InlineData("EGateLane", true)]
    [InlineData("SourceTimeZone", false)]
    [InlineData("ZoneCode", true)]
    public void Word_splitting_matches_whole_words_only(string name, bool expected) =>
        Assert.Equal(expected, Words(name).Any(w => Denylist.Contains(w)) || Denylist.Contains(string.Concat(Words(name).Take(2))));

    // "TimeZone" is a calendar term (IANA time zone of a source clock), not an operational zone.
    private static string[] Words(string name) =>
        PascalWords().Matches(name.Replace("TimeZone", "Tz", StringComparison.Ordinal)).Select(m => m.Value.ToLowerInvariant()).ToArray();

    [GeneratedRegex(@"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|\d+")]
    private static partial Regex PascalWords();
}
