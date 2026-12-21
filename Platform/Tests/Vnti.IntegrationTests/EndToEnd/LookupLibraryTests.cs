using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-072 (after AMAN's System &gt; Lookups): the country's lookup library. The seeded "purpose" lookup is in the
/// library; items are added, retired (never deleted) and exported; an import skips an existing lookup unless asked to
/// overwrite; and the next service version copies the library's active items in when it is submitted. Synthetic data only.
/// </summary>
public sealed class LookupLibraryTests(PostgresFixture postgres)
{
    [Fact]
    public async Task The_library_feeds_the_next_service_version_and_items_are_retired_not_deleted()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var supervisor = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        const string root = "/api/countries/TT/lookups";

        // The seed put the service's purpose list into the library.
        var list = await supervisor.GetFromJsonAsync<JsonElement>(root, ct);
        var purpose = list.EnumerateArray().Single(l => l.GetProperty("code").GetString() == "purpose");
        Assert.Equal(7, purpose.GetProperty("activeItems").GetInt32());
        Assert.Contains(purpose.GetProperty("usedBy").EnumerateArray(), u => u.GetString()!.StartsWith("TT-", StringComparison.Ordinal));

        // A new item; a duplicate code and a bad lookup code are refused.
        (await supervisor.PostAsJsonAsync($"{root}/purpose/items", new { code = "sport", label = new { en = "Sports event", ar = "حدث رياضي" } }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await supervisor.PostAsJsonAsync($"{root}/purpose/items", new { code = "sport", label = new { en = "Again" } }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await supervisor.PostAsJsonAsync(root, new { code = "Bad Code", name = new { en = "Bad" } }, ct)).StatusCode);

        // Retiring keeps the item, shown as not active; changing its code is refused.
        var view = await supervisor.GetFromJsonAsync<JsonElement>($"{root}/purpose", ct);
        var family = view.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("code").GetString() == "family").GetProperty("id").GetGuid();
        var retired = await (await supervisor.PostAsync($"{root}/purpose/items/{family}/retire", null, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.False(retired.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("code").GetString() == "family").GetProperty("active").GetBoolean());
        Assert.Equal(8, retired.GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await supervisor.PutAsJsonAsync($"{root}/purpose/items/{family}", new { code = "kin", label = new { en = "Family" } }, ct)).StatusCode);

        // Export carries retired items too; an import skips the existing lookup and adds a new one.
        var package = await supervisor.GetFromJsonAsync<JsonElement>($"{root}/export?codes=purpose", ct);
        Assert.Equal(8, Assert.Single(package.GetProperty("lookups").EnumerateArray()).GetProperty("items").GetArrayLength());
        var import = new
        {
            overwrite = false,
            package = new
            {
                format = 1,
                country = "TT",
                exportedAt = DateTimeOffset.UtcNow,
                lookups = new object[]
                {
                    new { code = "purpose", name = new { en = "Changed" }, items = Array.Empty<object>() },
                    new { code = "region", name = new { en = "Region" }, items = new[] { new { code = "north", label = new { en = "North" }, sortIndex = 0, activeFrom = DateTimeOffset.UnixEpoch, activeTo = (DateTimeOffset?)null } } },
                },
            },
        };
        var imported = await (await supervisor.PostAsJsonAsync($"{root}/import", import, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal("purpose", Assert.Single(imported.GetProperty("skipped").EnumerateArray()).GetString());
        Assert.Equal("region", Assert.Single(imported.GetProperty("created").EnumerateArray()).GetString());

        // The next service version copies the library's active items in: sport is offered, family no longer.
        await TravellerFlow.PublishVersionAsync(stack, "TT", _ => { }, ct);
        var versions = await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/products", ct);
        var latest = versions.EnumerateArray().Where(v => v.GetProperty("status").GetString() == "Published").MaxBy(v => v.GetProperty("versionNumber").GetInt32());
        using var definition = JsonDocument.Parse(latest.GetProperty("definitionJson").GetString()!);
        var options = definition.RootElement.GetProperty("lookups").GetProperty("purpose").EnumerateArray().Select(o => o.GetProperty("code").GetString()).ToList();
        Assert.Contains("sport", options);
        Assert.DoesNotContain("family", options);
    }
}
