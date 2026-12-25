using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// ADR-063 (walkthrough item 1): "Forgot password" for travellers (home service) and staff (country node). The answer
/// never tells whether an address has an account; the e-mailed code works once; a wrong code counts; a reset ends every
/// session of the account. Synthetic data only.
/// </summary>
public sealed class PasswordResetTests(PostgresFixture postgres)
{
    private const string NewPassword = "Synthetic-reset-password-42";

    private static async Task<string> ResetCodeAsync(HttpClient sim, string email, CancellationToken ct)
    {
        var mail = await PilotStack.WaitForAsync(
            () => sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct),
            m => m.EnumerateArray().Any(x => x.GetProperty("subject").GetString()!.Contains("password", StringComparison.OrdinalIgnoreCase)),
            "password reset e-mail");
        var body = mail.EnumerateArray().First(x => x.GetProperty("subject").GetString()!.Contains("password", StringComparison.OrdinalIgnoreCase)).GetProperty("body").GetString()!;
        return body.Split(' ').First(w => w.Length == 9 && w.EndsWith('.') && w[..8].All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c)) && w[..8].Any(char.IsAsciiLetterUpper)).TrimEnd('.');
    }

    [Fact]
    public async Task Signing_in_before_the_email_is_confirmed_names_the_reason()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var email = $"unconfirmed-{Guid.NewGuid():N}@example.test";
        (await home.PostAsJsonAsync("/auth/v1/register", new { email, password = PilotStack.Password, displayName = "Synthetic traveller" }, ct)).EnsureSuccessStatusCode();

        // The portal and the app lead to the page for the code; a wrong password does not say that the address exists.
        var refused = await home.PostAsJsonAsync("/auth/v1/login", new { email, password = PilotStack.Password }, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Equal("email-not-verified", (await refused.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("code").GetString());
        var wrong = await home.PostAsJsonAsync("/auth/v1/login", new { email, password = "Synthetic-wrong-password-1" }, ct);
        Assert.NotEqual("email-not-verified", (await wrong.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_traveller_resets_the_password_and_every_session_ends()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home");
        var sim = stack.Client("simulators");
        var email = $"reset-{Guid.NewGuid():N}@example.test";
        await TravellerFlow.RegisterAndSignInAsync(home, sim, email, ct);
        var session = await home.PostAsJsonAsync("/auth/v1/login", new { email, password = PilotStack.Password }, ct);
        var refresh = (await session.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("refreshToken").GetString();

        // The same answer for an address without an account, and no e-mail is sent for it.
        var unknown = $"nobody-{Guid.NewGuid():N}@example.test";
        Assert.Equal(HttpStatusCode.Accepted, (await home.PostAsJsonAsync("/auth/v1/forgot-password", new { email = unknown }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await home.PostAsJsonAsync("/auth/v1/forgot-password", new { email }, ct)).StatusCode);
        var code = await ResetCodeAsync(sim, email, ct);
        Assert.Equal(0, (await sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(unknown)}", ct)).GetArrayLength());

        // A weak password and a wrong code are refused; the right code works once.
        Assert.Equal(HttpStatusCode.BadRequest, (await home.PostAsJsonAsync("/auth/v1/reset-password", new { email, code, password = "short" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await home.PostAsJsonAsync("/auth/v1/reset-password", new { email, code = "WRONG234", password = NewPassword }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await home.PostAsJsonAsync("/auth/v1/reset-password", new { email, code = code.ToLowerInvariant(), password = NewPassword }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await home.PostAsJsonAsync("/auth/v1/reset-password", new { email, code, password = NewPassword }, ct)).StatusCode);

        // The old session cannot be renewed, the old password no longer works, the new one does.
        Assert.Equal(HttpStatusCode.Unauthorized, (await home.PostAsJsonAsync("/auth/v1/refresh", new { refreshToken = refresh }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await home.PostAsJsonAsync("/auth/v1/login", new { email, password = PilotStack.Password }, ct)).StatusCode);
        await PilotStack.SignInAsync(home, "/auth/v1/login", email, NewPassword);
    }

    [Fact]
    public async Task Five_wrong_codes_void_a_staff_reset_code()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var node = stack.Client("TT");
        var sim = stack.Client("simulators");
        const string email = "officer@tt.vnti.test";

        Assert.Equal(HttpStatusCode.Accepted, (await node.PostAsJsonAsync("/auth/v1/forgot-password", new { email }, ct)).StatusCode);
        var code = await ResetCodeAsync(sim, email, ct);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await node.PostAsJsonAsync("/auth/v1/reset-password", new { email, code = "WRONG234", password = NewPassword }, ct)).StatusCode);
        }

        // The right code no longer works; the password is unchanged.
        Assert.Equal(HttpStatusCode.BadRequest, (await node.PostAsJsonAsync("/auth/v1/reset-password", new { email, code, password = NewPassword }, ct)).StatusCode);
        await PilotStack.SignInAsync(node, "/auth/v1/login", email, PilotStack.Password);
    }
}
