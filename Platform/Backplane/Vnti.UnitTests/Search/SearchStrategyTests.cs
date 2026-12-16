using Vnti.Core.Domain.Enums;
using Vnti.Infra.Services.Search;
using Vnti.Infra.Services.Search.Strategies;

namespace Vnti.UnitTests.Search;

/// <summary>ADR-045: the strategies are the only gate between PostgreSQL and OpenSearch.</summary>
public sealed class SearchStrategyTests
{
    private static readonly string[] Forbidden =
    [
        "name", "givenName", "givenNames", "surname", "familyName", "dateOfBirth", "birth", "employer", "address",
        "answers", "sealedAnswers", "package", "documentNumber", "photo", "face", "email", "phone", "attachments",
    ];

    public static TheoryData<string> Strategies() => ["case", "authorisation", "profile"];

    [Theory]
    [MemberData(nameof(Strategies))]
    public void Index_carries_no_personal_or_protected_field(string name)
    {
        var strategy = Create(name);
        foreach (var field in strategy.Fields.Keys)
        {
            Assert.DoesNotContain(Forbidden, f => string.Equals(f, field, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Cases_and_profiles_live_in_separate_stores_and_indices()
    {
        var all = new[] { Create("case"), Create("authorisation"), Create("profile") };
        Assert.Equal(StoreKind.Node, all[0].Store);
        Assert.Equal(StoreKind.Node, all[1].Store);
        Assert.Equal(StoreKind.Vault, all[2].Store);
        Assert.Equal(3, all.Select(s => s.Index).Distinct().Count());
    }

    [Fact]
    public void Resolver_refuses_an_unknown_entity()
    {
        var resolver = new SearchSyncStrategyResolver([Create("case")]);
        Assert.Throws<InvalidOperationException>(() => resolver.For("Traveller"));
    }

    private static ISearchSyncStrategy Create(string name) => name switch
    {
        "case" => new CaseSearchStrategy(),
        "authorisation" => new AuthorisationSearchStrategy(),
        _ => new ProfileSearchStrategy(),
    };
}
