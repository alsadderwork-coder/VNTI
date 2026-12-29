using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Vnti.Simulation.Api;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-079: a passport without a chip is accepted after an officer of the home country compared a picture of its page.
/// Synthetic data only: the "page" is a drawn picture.
/// </summary>
public sealed class PassportWithoutChipTests(PostgresFixture postgres)
{
    private const string StaffPassword = "synthetic-profile-reviewer-password-8";

    [Fact]
    public async Task An_officer_checks_the_picture_before_the_profile_is_active()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Client("simulators");
        var email = $"nochip-{Guid.NewGuid():N}@example.test";
        var client = stack.Client("home-tt");
        PilotStack.UseToken(client, await TravellerFlow.RegisterAndSignInAsync(client, sim, email, ct));
        (await client.PutAsJsonAsync("/api/traveller/profile/personal", new { givenNames = "Rana", surname = $"Nochip{Guid.NewGuid():N}"[..14], dateOfBirth = "1991-03-03", nationality = "TTO" }, ct)).EnsureSuccessStatusCode();
        var page = Convert.ToBase64String(SyntheticPortrait.Passport("page"));

        async Task<Guid> PassportAsync(bool withoutChip)
        {
            var response = await client.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "TTO", number = $"NC{Random.Shared.Next(1000000, 9999999)}", expiresOn = "2034-01-01", withoutChip }, ct);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        }

        Task<HttpResponseMessage> AddPageAsync(Guid id, string content, string mediaType = "image/png") =>
            client.PostAsJsonAsync($"/api/traveller/profile/documents/{id}/page", new { mediaType, contentBase64 = content }, ct);
        Task<HttpResponseMessage> VerifyAsync() => client.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct);
        async Task<JsonElement> ProfileAsync() => await client.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        async Task<string?> StatusAsync() => (await ProfileAsync()).GetProperty("status").GetString();

        // A passport with a chip takes no page picture; one without needs it before the identity check.
        Assert.Equal(HttpStatusCode.Conflict, (await AddPageAsync(await PassportAsync(withoutChip: false), page)).StatusCode);
        var passport = await PassportAsync(withoutChip: true);
        var refused = await VerifyAsync();
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("photo page", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddPageAsync(passport, Convert.ToBase64String("%PDF-1.7"u8), "application/pdf")).StatusCode);
        (await AddPageAsync(passport, page)).EnsureSuccessStatusCode();

        (await VerifyAsync()).EnsureSuccessStatusCode();
        var waiting = await ProfileAsync();
        Assert.Equal("DocumentReview", waiting.GetProperty("status").GetString());
        var document = Assert.Single(waiting.GetProperty("documents").EnumerateArray());
        Assert.Equal((true, true, "NotPresent"), (document.GetProperty("withoutChip").GetBoolean(), document.GetProperty("hasPagePicture").GetBoolean(), document.GetProperty("chipStatus").GetString()));
        // Nothing changes under the officer's eyes, and the picture is on none of the traveller's lists.
        Assert.Equal(HttpStatusCode.Conflict, (await AddPageAsync(passport, page)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await VerifyAsync()).StatusCode);
        Assert.DoesNotContain("face:page", await client.GetStringAsync("/api/traveller/attachments", ct), StringComparison.Ordinal);
        (await client.GetAsync($"/api/traveller/profile/documents/{passport}/page", ct)).EnsureSuccessStatusCode();

        // The officer sees the typed data, the mark "no chip" and the picture; an ordinary traveller does not get there.
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/platform/document-reviews", ct)).StatusCode);
        var officer = await ReviewerAsync(stack, sim, ct);
        async Task<JsonElement> OpenCaseAsync() => Assert.Single((await officer.GetFromJsonAsync<JsonElement>("/api/platform/document-reviews", ct)).EnumerateArray(), c => c.GetProperty("travellerId").GetGuid() == waiting.GetProperty("travellerId").GetGuid());
        var @case = await OpenCaseAsync();
        Assert.True(@case.GetProperty("document").GetProperty("withoutChip").GetBoolean());
        Assert.Equal(Convert.FromBase64String(page), await officer.GetByteArrayAsync($"/api/platform/documents/{passport}/page", ct));

        Task<HttpResponseMessage> DecideAsync(JsonElement which, string decision, string? note) =>
            officer.PostAsJsonAsync($"/api/platform/document-reviews/{which.GetProperty("id").GetGuid()}/decide", new { decision, note }, ct);

        // A new picture is asked for with a reason, which the traveller reads on the profile and by e-mail.
        Assert.Equal(HttpStatusCode.BadRequest, (await DecideAsync(@case, "newPicture", null)).StatusCode);
        (await DecideAsync(@case, "newPicture", "The number is not readable.")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await DecideAsync(@case, "accept", null)).StatusCode);
        var asked = await ProfileAsync();
        Assert.Equal(("CorrectionRequired", "PictureRequested", "The number is not readable."), (asked.GetProperty("status").GetString(), asked.GetProperty("passportCheck").GetProperty("status").GetString(), asked.GetProperty("passportCheck").GetProperty("note").GetString()));
        // The unusable picture is not kept, so the passport step is open again and the check needs a new one.
        Assert.False(asked.GetProperty("documents").EnumerateArray().Single(d => d.GetProperty("id").GetGuid() == passport).GetProperty("hasPagePicture").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyAsync()).StatusCode);
        await PilotStack.WaitForAsync(() => sim.GetStringAsync($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct), m => m.Contains("The number is not readable.", StringComparison.Ordinal), "e-mail with the officer's note");

        // Accepted: active, and the evidence says an officer checked it, not a chip.
        (await AddPageAsync(passport, page)).EnsureSuccessStatusCode();
        (await VerifyAsync()).EnsureSuccessStatusCode();
        (await DecideAsync(await OpenCaseAsync(), "accept", null)).EnsureSuccessStatusCode();
        Assert.Equal("Active", await StatusAsync());

        // A new passport without a chip on an active profile always goes to a reviewer, with the picture.
        var renewed = await PassportAsync(withoutChip: true);
        Assert.Equal(HttpStatusCode.BadRequest, (await VerifyAsync()).StatusCode);
        (await AddPageAsync(renewed, page)).EnsureSuccessStatusCode();
        (await VerifyAsync()).EnsureSuccessStatusCode();
        Assert.Equal("ContinuityReview", await StatusAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await officer.GetAsync($"/api/platform/documents/{passport}/page", ct)).StatusCode);
        (await officer.GetAsync($"/api/platform/documents/{renewed}/page", ct)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task A_chip_that_could_not_be_read_is_told_apart_from_a_passport_without_one()
    {
        // ADR-083: the officer sees why there is no chip evidence, and the record says so afterwards.
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Client("simulators");
        var client = stack.Client("home-tt");
        PilotStack.UseToken(client, await TravellerFlow.RegisterAndSignInAsync(client, sim, $"unread-{Guid.NewGuid():N}@example.test", ct));
        (await client.PutAsJsonAsync("/api/traveller/profile/personal", new { fullName = $"Rana Unread{Guid.NewGuid():N}"[..18], dateOfBirth = "1991-03-03", nationality = "TTO" }, ct)).EnsureSuccessStatusCode();
        var added = await client.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", number = $"NC{Random.Shared.Next(1000000, 9999999)}", expiresOn = "2034-01-01", withoutChip = true, chipUnreadable = true }, ct);
        added.EnsureSuccessStatusCode();
        var id = (await added.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        (await client.PostAsJsonAsync($"/api/traveller/profile/documents/{id}/page", new { mediaType = "image/png", contentBase64 = Convert.ToBase64String(SyntheticPortrait.Passport("page")) }, ct)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();

        var officer = await ReviewerAsync(stack, sim, ct);
        var @case = (await officer.GetFromJsonAsync<JsonElement>("/api/platform/document-reviews", ct)).EnumerateArray().Single(c => c.GetProperty("documentId").GetGuid() == id);
        var document = @case.GetProperty("document");
        Assert.Equal((true, "NotReadable", "TTO"), (document.GetProperty("chipUnreadable").GetBoolean(), document.GetProperty("chipStatus").GetString(), document.GetProperty("issuingCountry").GetString()));
        (await officer.PostAsJsonAsync($"/api/platform/document-reviews/{@case.GetProperty("id").GetGuid()}/decide", new { decision = "accept", note = (string?)null }, ct)).EnsureSuccessStatusCode();
        var profile = await client.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        Assert.Equal("Active", profile.GetProperty("status").GetString());
        Assert.Equal("NotReadable", profile.GetProperty("documents")[0].GetProperty("chipStatus").GetString());
    }

    [Fact]
    public async Task A_refused_passport_leaves_the_profile_and_another_one_can_be_added()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var sim = stack.Client("simulators");
        var client = stack.Client("home-tt");
        PilotStack.UseToken(client, await TravellerFlow.RegisterAndSignInAsync(client, sim, $"nochip-{Guid.NewGuid():N}@example.test", ct));
        (await client.PutAsJsonAsync("/api/traveller/profile/personal", new { givenNames = "Rana", surname = $"Refused{Guid.NewGuid():N}"[..14], dateOfBirth = "1991-03-03", nationality = "TTO" }, ct)).EnsureSuccessStatusCode();
        var added = await client.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "TTO", number = $"NC{Random.Shared.Next(1000000, 9999999)}", expiresOn = "2034-01-01", withoutChip = true }, ct);
        var id = (await added.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        (await client.PostAsJsonAsync($"/api/traveller/profile/documents/{id}/page", new { mediaType = "image/png", contentBase64 = Convert.ToBase64String(SyntheticPortrait.Passport("page")) }, ct)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();

        var officer = await ReviewerAsync(stack, sim, ct);
        var @case = (await officer.GetFromJsonAsync<JsonElement>("/api/platform/document-reviews", ct)).EnumerateArray().Single(c => c.GetProperty("documentId").GetGuid() == id);
        (await officer.PostAsJsonAsync($"/api/platform/document-reviews/{@case.GetProperty("id").GetGuid()}/decide", new { decision = "refuse", note = "This is not a passport page." }, ct)).EnsureSuccessStatusCode();

        var profile = await client.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct);
        Assert.Equal(("CorrectionRequired", 0, "Refused"), (profile.GetProperty("status").GetString(), profile.GetProperty("documents").GetArrayLength(), profile.GetProperty("passportCheck").GetProperty("status").GetString()));
        (await client.PostAsJsonAsync("/api/traveller/profile/documents", new { documentType = "P", issuingCountry = "TTO", number = $"OK{Random.Shared.Next(1000000, 9999999)}", expiresOn = "2034-01-01" }, ct)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/traveller/profile/verify-identity", new { faceToken = $"face-{Guid.NewGuid():N}" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal("Active", (await client.GetFromJsonAsync<JsonElement>("/api/traveller/profile", ct)).GetProperty("status").GetString());
    }

    private static async Task<HttpClient> ReviewerAsync(PilotStack stack, HttpClient sim, CancellationToken ct)
    {
        var admin = await TravellerFlow.SignedInAsync(stack, "TT", "admin@tt.vnti.test");
        var email = $"page-reviewer-{Guid.NewGuid():N}@tt.vnti.test";
        (await admin.PostAsJsonAsync("/api/countries/TT/users", new { email, displayName = "Profile reviewer", role = "profile-reviewer" }, ct)).EnsureSuccessStatusCode();
        var mail = await PilotStack.WaitForAsync(() => sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct), m => m.GetArrayLength() > 0, "invitation e-mail");
        var code = mail[0].GetProperty("body").GetString()!.Split(' ').First(w => w.Length == 11 && w.EndsWith('.')).TrimEnd('.');
        var node = stack.Client("TT");
        (await node.PostAsJsonAsync("/auth/v1/accept-invitation", new { email, code, password = StaffPassword }, ct)).EnsureSuccessStatusCode();
        var officer = stack.Client("home-tt");
        PilotStack.UseToken(officer, await PilotStack.SignInAsync(node, "/auth/v1/login", email, StaffPassword));
        return officer;
    }
}
