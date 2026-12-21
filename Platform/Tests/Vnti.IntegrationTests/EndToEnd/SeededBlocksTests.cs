using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-070: the seed publishes reusable blocks and the seeded services place them instead of repeating their steps;
/// a draft version can be deleted, a published one cannot.
/// </summary>
public sealed class SeededBlocksTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Seeded_services_place_the_seeded_blocks_and_only_drafts_are_deleted()
    {
        await using var stack = await PilotStack.StartAsync(postgres, (_, builder) => builder.UseSetting("Seed:CountryPack", "true"));
        var ct = TestContext.Current.CancellationToken;
        var supervisor = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");

        var blocks = await PilotStack.WaitForAsync(() => supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/workflow/blocks", ct),
            b => b.EnumerateArray().Count(x => x.GetProperty("status").GetString() == "Published") == 3, "TT's seeded blocks");
        Assert.Equal(["passport-checks", "risk-by-nationality", "trip-recheck"], blocks.EnumerateArray().Select(b => b.GetProperty("code").GetString()!).Order(StringComparer.Ordinal));

        var products = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/products", ct);
        var service = products.EnumerateArray().First(p => p.GetProperty("productCode").GetString() == "TT-PRECLEARANCE");
        using var design = JsonDocument.Parse(service.GetProperty("designJson").GetString()!);
        var placed = design.RootElement.GetProperty("workflow").GetProperty("steps").EnumerateArray()
            .Where(s => s.GetProperty("type").GetString() == "block").Select(s => s.GetProperty("block").GetString()!).ToList();
        Assert.Equal(["passport-checks", "risk-by-nationality", "trip-recheck"], placed.Order(StringComparer.Ordinal));
        Assert.Contains("\"checks:screen\"", service.GetProperty("definitionJson").GetString()!, StringComparison.Ordinal);

        // A new draft version can be deleted; the published version cannot.
        var draft = await supervisor.PostAsJsonAsync("/api/countries/TT/products", new { productCode = "TT-PRECLEARANCE", name = "Draft to delete", definition = design.RootElement }, ct);
        Assert.True(draft.IsSuccessStatusCode, await draft.Content.ReadAsStringAsync(ct));
        var draftId = (await draft.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await supervisor.DeleteAsync($"/api/countries/TT/products/{draftId}", ct)).StatusCode);
        var after = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/products", ct);
        Assert.DoesNotContain(after.EnumerateArray(), p => p.GetProperty("id").GetGuid() == draftId);
        Assert.Equal(HttpStatusCode.Conflict, (await supervisor.DeleteAsync($"/api/countries/TT/products/{service.GetProperty("id").GetGuid()}", ct)).StatusCode);
    }
}
