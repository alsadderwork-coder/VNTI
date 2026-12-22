using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;
using Vnti.Contracts.Credentials;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-037 decision 2: where the home country switches it on, destination answers are sealed to the destination
/// node's published key, so the home service stores and forwards them without being able to read them. The app may
/// seal them itself. Synthetic data only.
/// </summary>
public sealed class SealedAnswersTests(PostgresFixture postgres)
{
    private static readonly Dictionary<string, string> PurposeAnswers = new() { ["purpose"] = "Tourism" };

    [Fact]
    public async Task Answers_sealed_at_home_reach_the_destination_and_are_never_stored_readable_at_home()
    {
        // ADR-051: the visitor is hosted by TT, which decides first, so TT's home seals here.
        await using var stack = await PilotStack.StartAsync(postgres, configureHome: (country, builder) => builder.UseSetting("Home:SealedAnswers", country == "TT" ? "true" : "false"));
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        // ADR-063: the seeded pre-clearances ask nothing; both destinations ask a question here.
        await TravellerFlow.PublishVersionAsync(stack, "JM", TravellerFlow.AddPurpose, ct, home);
        await TravellerFlow.PublishVersionAsync(stack, "TT", TravellerFlow.AddPurpose, ct, home);

        var keys = await home.GetFromJsonAsync<JsonElement>("/answer-keys", ct);
        Assert.True(keys.GetProperty("sealedAnswers").GetBoolean());
        Assert.Equal(["JM", "TT"], keys.GetProperty("keys").EnumerateArray().Select(k => k.GetProperty("country").GetString()).Order().ToArray());

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"sealed-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Rosa", $"Sealed{Guid.NewGuid():N}"[..12], $"SEA{Random.Shared.Next(1000000, 9999999)}", ct);
        var purpose = $"Conference {Guid.NewGuid():N}";
        var answers = new Dictionary<string, string>(TravellerFlow.Answers) { ["purpose"] = purpose };
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["JM", "TT"], ct, answers);

        // The home service holds only the sealed form: no table or queued message carries the answer.
        await using (var vault = new NpgsqlConnection(stack.VaultDatabases["TT"]))
        {
            await vault.OpenAsync(ct);
            Assert.Equal(0L, await ScalarAsync<long>(vault, $"SELECT count(*) FROM destination_draft WHERE answers_json <> '{{}}' OR sealed_answers IS NULL", ct));
            Assert.Equal(0L, await ScalarAsync<long>(vault, "SELECT count(*) FROM outbox_message WHERE payload_json LIKE '%' || @p || '%'", ct, purpose));
            Assert.Equal(0L, await ScalarAsync<long>(vault, "SELECT count(*) FROM destination_draft WHERE sealed_answers LIKE '%' || @p || '%'", ct, purpose));
        }

        // Each destination opened them with its own key.
        foreach (var country in new[] { "JM", "TT" })
        {
            var officer = await TravellerFlow.SignedInAsync(stack, country, $"officer@{country.ToLowerInvariant()}.vnti.test");
            // JM receives the application only after TT, the primary country, approves it (ADR-049).
            var queue = await PilotStack.WaitForAsync(() => officer.GetFromJsonAsync<JsonElement>($"/api/countries/{country}/applications", ct), q => q.GetArrayLength() >= 1, $"{country} case");
            var detail = await officer.GetFromJsonAsync<JsonElement>($"/api/countries/{country}/applications/{queue[0].GetProperty("id").GetGuid()}", ct);
            Assert.Equal(purpose, detail.GetProperty("package").GetProperty("answers").GetProperty("purpose").GetString());
        }
    }

    [Fact]
    public async Task The_app_seals_answers_itself_and_the_destination_refuses_them_for_another_product()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt"); // ADR-051: hosted by TT, which decides first
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        await TravellerFlow.PublishVersionAsync(stack, "JM", TravellerFlow.AddPurpose, ct, home);
        await TravellerFlow.PublishVersionAsync(stack, "TT", TravellerFlow.AddPurpose, ct, home);
        var keys = await home.GetFromJsonAsync<JsonElement>("/answer-keys", ct);
        Assert.False(keys.GetProperty("sealedAnswers").GetBoolean());
        JsonObject KeyOf(string country) => JsonNode.Parse(keys.GetProperty("keys").EnumerateArray().Single(k => k.GetProperty("country").GetString() == country).GetProperty("jwk").GetRawText())!.AsObject();

        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"app-sealed-{Guid.NewGuid():N}@example.test", ct));
        await TravellerFlow.ActivateProfileAsync(home, "Omar", $"AppSeal{Guid.NewGuid():N}"[..12], $"APS{Random.Shared.Next(1000000, 9999999)}", ct);

        // Both forms at once are refused.
        var both = await home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new[] { new { destination = "TT", productCode = "TT-PRECLEARANCE", expedited = false, answers = PurposeAnswers, sealedAnswers = SealedAnswers.Seal("TT-PRECLEARANCE", PurposeAnswers, KeyOf("TT")) } },
        }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, both.StatusCode);

        // TT: sealed for the right product, accepted. JM: sealed for another product, refused by JM on intake.
        var submitted = await home.PostAsJsonAsync("/api/traveller/submissions", new
        {
            consentGiven = true,
            items = new object[]
            {
                new { destination = "TT", productCode = "TT-PRECLEARANCE", expedited = false, answers = new Dictionary<string, string>(), sealedAnswers = SealedAnswers.Seal("TT-PRECLEARANCE", PurposeAnswers, KeyOf("TT")) },
                new { destination = "JM", productCode = "JM-PRECLEARANCE", expedited = false, answers = new Dictionary<string, string>(), sealedAnswers = SealedAnswers.Seal("TT-PRECLEARANCE", PurposeAnswers, KeyOf("JM")) },
            },
        }, ct);
        Assert.True(submitted.IsSuccessStatusCode, await submitted.Content.ReadAsStringAsync(ct));
        // ADR-049: TT (the first item, so the primary country) decides first; JM receives its application after TT approves.
        // ADR-074 as amended: TT charges nothing at application.
        await TravellerFlow.WaitForStatusAsync(home, "JM", "NotAccepted", ct);

        // A key the destination does not publish is refused at home before anything is sent (ADR-051: JM is asked
        // again by an amendment of the one application).
        var application = (await home.GetFromJsonAsync<JsonElement>("/api/traveller/submissions", ct)).EnumerateArray().Single(a => a.GetProperty("open").GetBoolean()).GetProperty("id").GetGuid();
        var stale = await home.PostAsJsonAsync($"/api/traveller/submissions/{application}/countries", new
        {
            consentGiven = true,
            items = new[] { new { destination = "JM", productCode = "JM-PRECLEARANCE", expedited = false, answers = new Dictionary<string, string>(), sealedAnswers = SealedAnswers.Seal("JM-PRECLEARANCE", PurposeAnswers, KeyOf("TT")) } },
        }, ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql, CancellationToken ct, string? parameter = null)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        if (parameter is not null)
        {
            command.Parameters.AddWithValue("p", parameter);
        }

        return (T)(await command.ExecuteScalarAsync(ct))!;
    }
}
