using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Catalogue;

/// <summary>ADR-072: how a submitted service takes its lookups from the country's library.</summary>
public sealed class LookupLibraryTests
{
    private static IReadOnlyList<LookupOption> Options(params string[] codes) => codes.Select(c => new LookupOption(c, new LocalText("en", c))).ToList();

    [Fact]
    public void The_library_replaces_a_named_lookup_and_the_service_copy_stays_for_one_the_library_lacks()
    {
        var own = new Dictionary<string, IReadOnlyList<LookupOption>> { ["purpose"] = Options("tourism"), ["legacy"] = Options("a") };
        var library = new Dictionary<string, IReadOnlyList<LookupOption>> { ["purpose"] = Options("tourism", "sport"), ["region"] = Options("north"), ["unused"] = Options("x"), ["empty"] = [] };

        var resolved = Lookup.Resolve(own, ["region", "empty", null], library)!;

        Assert.Equal(["tourism", "sport"], resolved["purpose"].Select(o => o.Code));
        Assert.Equal(["a"], resolved["legacy"].Select(o => o.Code));
        Assert.Equal(["north"], resolved["region"].Select(o => o.Code));
        Assert.False(resolved.ContainsKey("unused"));

        // A named lookup with no active item in the library and none of the service's own is left out, so validation names it.
        Assert.False(resolved.ContainsKey("empty"));
    }

    [Fact]
    public void A_service_without_lookups_gets_the_always_named_one_only_when_the_library_has_it()
    {
        var library = new Dictionary<string, IReadOnlyList<LookupOption>> { ["purpose"] = Options("tourism") };
        Assert.Equal(["purpose"], Lookup.Resolve(null, [], library, "purpose")!.Keys);
        Assert.Null(Lookup.Resolve(null, [], new Dictionary<string, IReadOnlyList<LookupOption>>(), "purpose"));
    }

    [Fact]
    public void Library_codes_and_items_follow_the_service_lookup_rules()
    {
        Assert.True(Lookup.IsLookupCode("visa-class"));
        Assert.False(Lookup.IsLookupCode("Visa"));
        Assert.False(Lookup.IsLookupCode("1st"));
        Assert.Empty(Lookup.NameProblems("purpose", new LocalText("en", "Purpose of travel"), "en"));
        Assert.NotEmpty(Lookup.NameProblems("purpose", new LocalText("ar", "غرض"), "en"));
        Assert.Empty(Lookup.ItemProblems("purpose", "TOURISM_1", new LocalText("en", "Tourism"), "en"));
        Assert.NotEmpty(Lookup.ItemProblems("purpose", "has space", new LocalText("en", "x"), "en"));
    }
}
