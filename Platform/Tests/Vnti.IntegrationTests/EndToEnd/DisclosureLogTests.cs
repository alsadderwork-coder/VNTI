using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// The traveller's disclosure log (FR-AUD-011): the destination application, a carrier check reported by
/// the destination node, and a border check the destination's law withholds, recorded with its legal basis
/// but not shown to the traveller.
/// </summary>
public sealed class DisclosureLogTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Traveller_sees_who_received_what_except_entries_withheld_by_law()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt"); // ADR-051: a visitor applying to TT is hosted by TT
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, $"log-{Guid.NewGuid():N}@example.test", ct));
        var passport = $"DL{Random.Shared.Next(1000000, 9999999)}";
        await TravellerFlow.ActivateProfileAsync(home, "Rania", $"Log{Guid.NewGuid():N}"[..12], passport, ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct);
        await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);

        foreach (var clientId in new[] { "carrier-tt", "border-tt" })
        {
            var check = await (await sim.PostAsJsonAsync("/verifier/v1/check", new { clientId, documentNumber = passport, issuingCountry = "JOR" }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
            Assert.Equal("authorised", check.GetProperty("result").GetString());
        }

        var log = await PilotStack.WaitForAsync(
            async () => (await home.GetFromJsonAsync<JsonElement>("/api/traveller/disclosures", ct)).EnumerateArray().ToList(),
            l => l.Any(e => e.GetProperty("recipientKind").GetString() == "Carrier"),
            "carrier disclosure");
        var destination = log.Single(e => e.GetProperty("recipientKind").GetString() == "Destination");
        Assert.Equal("TT", destination.GetProperty("recipient").GetString());
        Assert.Contains(destination.GetProperty("fields").EnumerateArray(), f => f.GetString() == "document.number");

        var carrier = log.Single(e => e.GetProperty("recipientKind").GetString() == "Carrier");
        Assert.Equal("Synthetic Air", carrier.GetProperty("recipient").GetString());
        Assert.Equal("verification:carrier", carrier.GetProperty("purpose").GetString());
        Assert.Equal(["authorisation.status", "authorisation.validity"], carrier.GetProperty("fields").EnumerateArray().Select(f => f.GetString()));

        // The border check was withheld: stored with its legal basis, absent from the traveller's view and export.
        await PilotStack.WaitForAsync(() => WithheldAsync(stack, ct), basis => basis is not null, "withheld record");
        Assert.Equal("TT synthetic border security exemption (test only)", await WithheldAsync(stack, ct));
        Assert.DoesNotContain(log, e => e.GetProperty("recipientKind").GetString() == "Verifier");
        var export = await home.GetFromJsonAsync<JsonElement>("/api/traveller/data-export", ct);
        Assert.DoesNotContain("Border authority", export.GetProperty("disclosureLog").GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(passport, carrier.GetRawText(), StringComparison.Ordinal);
    }

    private static async Task<string?> WithheldAsync(PilotStack stack, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(stack.VaultDatabases["TT"]);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT withheld_legal_basis FROM disclosure_record WHERE recipient_kind = 'Verifier' AND withheld_legal_basis IS NOT NULL LIMIT 1", connection);
        return await command.ExecuteScalarAsync(ct) as string;
    }
}
