using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnti.Wallet.App.Services;

/// <summary>A refusal or failure from the home service, with the message it gave.</summary>
/// <param name="code">The service's own name for the problem, such as "application-open"; null when it gave none.</param>
public sealed class HomeException(string message, HttpStatusCode status, string? code = null, DateTimeOffset? retryAt = null) : Exception(message)
{
    /// <summary>When a locked account may be tried again.</summary>
    public DateTimeOffset? RetryAt { get; } = retryAt;

    public HttpStatusCode Status { get; } = status;

    public string? Code { get; } = code;

    /// <summary>The service refused what was sent (4xx); anything else is a failure of the service.</summary>
    public bool IsRefusal => Status < HttpStatusCode.InternalServerError;
}

/// <summary>
/// The traveller's session with the home service; the calls it carries are in HomeApi.Traveller.cs. The refresh token is kept in
/// the <see cref="SessionVault"/>; the access token only in memory. A 401 triggers one refresh, then the session ends.
/// </summary>
public sealed partial class HomeApi(HttpClient http, SessionVault vault)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private string? _accessToken;

    public event EventHandler? SessionEnded;

    public SessionVault Vault { get; } = vault;

    /// <summary>The app is locked: what was open in memory goes as well.</summary>
    public void Lock() => _accessToken = null;

    /// <summary>Another person signs in on this phone: the kept sign-in and what belongs to it go.</summary>
    public void Forget() => Clear();

    public static Uri BaseUrl => AppSettings.HomeBaseUrl;

    /// <summary>
    /// Restores the saved session at start, under the opening's own screen. Null means there is none, or the service ended
    /// it; a service that cannot be reached throws, and the session is kept for the next try.
    /// </summary>
    public async Task<TravellerSessionView?> RestoreAsync(bool quiet = true)
    {
        if (await Vault.ReadAsync() is null || !await RefreshAsync(quiet))
        {
            return null;
        }

        try
        {
            return await GetAsync<TravellerSessionView>("/api/traveller/session", CancellationToken.None, quiet);
        }
        catch (HomeException e) when (e.Status == HttpStatusCode.Unauthorized)
        {
            // The account is gone (a deleted profile, a test stack that was reset).
            return null;
        }
    }

    /// <param name="remember">Signed in for 30 days since the last use instead of 12 hours (ADR-096).</param>
    public async Task SignInAsync(string email, string password, bool remember, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(Url("/auth/v1/login"), new { email, password, remember }, ct);
        await StoreTokensAsync(response, token => Vault.SignedInAsync(email, token), ct);
    }

    /// <summary>The nationality is checked before the account exists (ADR-063); the language is that of the e-mails.</summary>
    public Task RegisterAsync(string email, string password, string displayName, string nationality, string language, CancellationToken ct) =>
        AskAsync("/auth/v1/register", new { email, password, displayName, language, nationality }, ct);

    public Task VerifyEmailAsync(string email, string code, CancellationToken ct) => AskAsync("/auth/v1/verify-email", new { email, code }, ct);

    public Task ResendCodeAsync(string email, CancellationToken ct) => AskAsync("/auth/v1/resend-code", new { email }, ct);

    /// <summary>The answer is the same whether or not the address has an account.</summary>
    public Task ForgotPasswordAsync(string email, CancellationToken ct) => AskAsync("/auth/v1/forgot-password", new { email }, ct);

    public Task ResetPasswordAsync(string email, string code, string password, CancellationToken ct) => AskAsync("/auth/v1/reset-password", new { email, code, password }, ct);

    public async Task SignOutAsync()
    {
        if (await Vault.ReadAsync() is { } refresh)
        {
            try
            {
                using var _ = await http.PostAsJsonAsync(Url("/auth/v1/logout"), new { refreshToken = refresh });
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                // Signing out locally does not depend on reaching the home service.
            }
        }

        End();
    }

    /// <summary>The traveller's own copy of their data, while they save or send it from Android's share screen.</summary>
    public static string ExportFile => Path.Combine(FileSystem.CacheDirectory, "vnti-my-data.json");

    private static Uri Url(string path) => new(BaseUrl, path);

    /// <summary>A call that needs no session and has no answer of its own.</summary>
    private async Task AskAsync(string path, object body, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(Url(path), body, Json, ct);
        await EnsureAsync(response, ct);
    }

    /// <summary>Public information, read without a session.</summary>
    private async Task<T?> PublicAsync<T>(string path, CancellationToken ct, bool quiet = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Url(path));
        request.Options.Set(BusyHandler.Quiet, quiet);
        using var response = await http.SendAsync(request, ct);
        await EnsureAsync(response, ct);
        return response.StatusCode == HttpStatusCode.NoContent ? default : await response.Content.ReadFromJsonAsync<T>(Json, ct);
    }

    private Task<T> GetAsync<T>(string path, CancellationToken ct, bool quiet = false) => SendAsync<T>(HttpMethod.Get, path, null, ct, quiet);

    private Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct, bool quiet = false) =>
        SendAsync(method, path, body, async content => (await content.ReadFromJsonAsync<T>(Json, ct))!, quiet, ct);

    private Task<byte[]> BytesAsync(string path, CancellationToken ct, bool quiet = false) => SendAsync(HttpMethod.Get, path, null, content => content.ReadAsByteArrayAsync(ct), quiet, ct);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, Func<HttpContent, Task<T>> read, bool quiet, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(method, Url(path));
            request.Options.Set(BusyHandler.Quiet, quiet);
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: Json);
            }

            if (_accessToken is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
            }

            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0 && await RefreshAsync(quiet))
            {
                continue;
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                End();
            }

            await EnsureAsync(response, ct);
            if (response.StatusCode == HttpStatusCode.NoContent || response.Content.Headers.ContentLength == 0)
            {
                return default!;
            }

            return await read(response.Content);
        }
    }

    private async Task<bool> RefreshAsync(bool quiet)
    {
        await _refresh.WaitAsync();
        try
        {
            if (await Vault.ReadAsync() is not { } refresh)
            {
                return false;
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, Url("/auth/v1/refresh")) { Content = JsonContent.Create(new { refreshToken = refresh }, options: Json) };
            request.Options.Set(BusyHandler.Quiet, quiet);
            using var response = await http.SendAsync(request);
            if (response.StatusCode >= HttpStatusCode.InternalServerError)
            {
                // The service is in trouble, not the session: keep it and say so.
                await EnsureAsync(response, CancellationToken.None);
            }

            if (!response.IsSuccessStatusCode)
            {
                End();
                return false;
            }

            await StoreTokensAsync(response, Vault.KeepAsync, CancellationToken.None);
            return true;
        }
        finally
        {
            _refresh.Release();
        }
    }

    private async Task StoreTokensAsync(HttpResponseMessage response, Func<string, Task> keep, CancellationToken ct)
    {
        await EnsureAsync(response, ct);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(Json, ct);
        _accessToken = body?["accessToken"]?.GetValue<string>() ?? throw new HomeException(L.T("app.error.failedBody"), response.StatusCode);
        await keep(body["refreshToken"]?.GetValue<string>() ?? string.Empty);
    }

    private void End()
    {
        Clear();
        SessionEnded?.Invoke(this, EventArgs.Empty);
    }

    private void Clear()
    {
        _accessToken = null;
        Vault.Forget();
        ChipPortrait.Forget();
        PrintedMrz.Forget();
        File.Delete(ExportFile);
        FlowDraft.Forget();
    }

    private static async Task EnsureAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string? message = null;
        string? code = null;
        DateTimeOffset? retryAt = null;
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonObject>(Json, ct);
            message = problem?["detail"]?.GetValue<string>() ?? problem?["error"]?.GetValue<string>() ?? problem?["title"]?.GetValue<string>();
            code = problem?["code"]?.GetValue<string>();
            retryAt = problem?["retryAt"]?.GetValue<DateTimeOffset?>();
        }
        catch (JsonException)
        {
        }
        catch (NotSupportedException)
        {
        }

        throw new HomeException(message ?? $"{L.T("app.error.failedBody")} ({(int)response.StatusCode})", response.StatusCode, code, retryAt);
    }
}
