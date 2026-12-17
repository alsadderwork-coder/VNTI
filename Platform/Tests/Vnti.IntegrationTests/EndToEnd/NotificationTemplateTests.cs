using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Destination notification templates (FR-NOT-002): the destination's text, in the traveller's language,
/// replaces the home's built-in text; unknown placeholders are refused so case content cannot leak (FR-NOT-003).
/// </summary>
public sealed class NotificationTemplateTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Traveller_gets_the_destination_template_in_their_language()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt"); // ADR-051: a visitor applying to TT is hosted by TT
        var sim = stack.Client("simulators");
        var tt = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");

        var refused = await tt.PostAsJsonAsync("/api/countries/TT/notification-templates", new { eventKey = "Granted", language = "en", channel = "email", subject = "Decision {reasonCode}", body = "x" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        (await tt.PostAsJsonAsync("/api/countries/TT/notification-templates", new { eventKey = "default", language = "ar", channel = "email", subject = "تحديث الطلب {applicationNumber}", body = "حالة طلبك إلى {destination}: {status}." }, ct)).EnsureSuccessStatusCode();
        (await tt.PostAsJsonAsync("/api/countries/TT/notification-templates", new { eventKey = "Granted", language = "en", channel = "email", subject = "Old text", body = "Old" }, ct)).EnsureSuccessStatusCode();
        var second = await (await tt.PostAsJsonAsync("/api/countries/TT/notification-templates", new { eventKey = "Granted", language = "en", channel = "email", subject = "Approved: {applicationNumber}", body = "Welcome to {destination}." }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(2, second.GetProperty("templateVersion").GetInt32());
        var catalogue = await tt.GetFromJsonAsync<JsonElement>("/api/countries/TT/notification-templates", ct);
        Assert.Equal(2, catalogue.GetProperty("current").GetArrayLength());

        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        var email = $"notice-{Guid.NewGuid():N}@example.test";
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, email, ct));
        (await home.PutAsJsonAsync("/api/traveller/language", new { language = "ar" }, ct)).EnsureSuccessStatusCode();
        await TravellerFlow.ActivateProfileAsync(home, "Noor", $"Note{Guid.NewGuid():N}"[..12], $"NT{Random.Shared.Next(1000000, 9999999)}", ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct);
        var drafts = await TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct);
        var number = drafts.Single(d => d.GetProperty("destination").GetString() == "TT").GetProperty("applicationNumber").GetString();

        // Arabic has only the default template, so it is used for Granted too; the English Granted text is not.
        var mail = await PilotStack.WaitForAsync(
            async () => (await sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct)).EnumerateArray().ToList(),
            m => m.Any(x => x.GetProperty("body").GetString()!.Contains("Granted", StringComparison.Ordinal)),
            "granted notice");
        var granted = mail.First(x => x.GetProperty("body").GetString()!.Contains("Granted", StringComparison.Ordinal));
        Assert.Equal($"تحديث الطلب {number}", granted.GetProperty("subject").GetString());
        Assert.Equal("حالة طلبك إلى TT: Granted.", granted.GetProperty("body").GetString());
        Assert.DoesNotContain(mail, x => x.GetProperty("subject").GetString()!.StartsWith("Approved", StringComparison.Ordinal));
    }
}
