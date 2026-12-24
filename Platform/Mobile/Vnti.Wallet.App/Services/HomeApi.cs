using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vnti.Wallet.App.Services;

/// <summary>A refusal or failure from the home service, with the message it gave.</summary>
public sealed class HomeException(string message, HttpStatusCode status) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
}

/// <summary>
/// The traveller's session with the home service and the traveller API calls the app makes. The refresh token is kept in
/// SecureStorage; the access token only in memory. A 401 triggers one refresh, then the session ends.
/// </summary>
public sealed class HomeApi(HttpClient http)
{
    private const string RefreshKey = "vnti.refresh-token";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private string? _accessToken;

    public event EventHandler? SessionEnded;

    public static Uri BaseUrl => AppSettings.HomeBaseUrl;

    /// <summary>
    /// Restores the saved session at start, under the opening's own screen. False means there is none, or the service ended
    /// it; a service that cannot be reached throws, and the session is kept for the next try.
    /// </summary>
    public async Task<bool> RestoreAsync() => await SecureStorage.Default.GetAsync(RefreshKey) is not null && await RefreshAsync(quiet: true);

    public async Task SignInAsync(string email, string password, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(Url("/auth/v1/login"), new { email, password }, ct);
        await StoreTokensAsync(response, ct);
    }

    public async Task RegisterAsync(string email, string password, string displayName, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(Url("/auth/v1/register"), new { email, password, displayName }, ct);
        await EnsureAsync(response, ct);
    }

    public async Task VerifyEmailAsync(string email, string code, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(Url("/auth/v1/verify-email"), new { email, code }, ct);
        await EnsureAsync(response, ct);
    }

    public async Task SignOutAsync()
    {
        if (await SecureStorage.Default.GetAsync(RefreshKey) is { } refresh)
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

    public Task<ProfileView> ProfileAsync(CancellationToken ct) => GetAsync<ProfileView>("/api/traveller/profile", ct);

    public Task<ProfileView> SavePersonalAsync(PersonalDetails details, CancellationToken ct) =>
        SendAsync<ProfileView>(HttpMethod.Put, "/api/traveller/profile/personal", new { details.GivenNames, details.Surname, dateOfBirth = details.DateOfBirth.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), details.Nationality }, ct);

    public Task<ProfileView> AddPassportAsync(string issuingCountry, string number, DateOnly expiresOn, CancellationToken ct) =>
        SendAsync<ProfileView>(HttpMethod.Post, "/api/traveller/profile/documents", new { documentType = "P", issuingCountry, number, expiresOn = expiresOn.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }, ct);

    /// <summary>ADR-063: the home service's Active/Chip Authentication challenge, asked while the passport is still on the phone.</summary>
    public Task<ChipChallengeView> ChipChallengeAsync(byte[]? dg14, byte[]? dg15, CancellationToken ct) =>
        SendAsync<ChipChallengeView>(HttpMethod.Post, "/api/traveller/profile/chip/challenge", new { dg14 = dg14 is null ? null : Convert.ToBase64String(dg14), dg15 = dg15 is null ? null : Convert.ToBase64String(dg15) }, ct, quiet: true);

    /// <summary>ADR-075: opens one live face capture with the home country's identity provider.</summary>
    public Task<IdentityCaptureView> StartIdentityCaptureAsync(CancellationToken ct) =>
        SendAsync<IdentityCaptureView>(HttpMethod.Post, "/api/traveller/profile/identity-capture", null, ct);

    public Task<ProfileView> VerifyIdentityAsync(string faceToken, ChipDataInput chip, CancellationToken ct) =>
        SendAsync<ProfileView>(HttpMethod.Post, "/api/traveller/profile/verify-identity", new { faceToken, chip }, ct);

    public async Task<IReadOnlyList<CatalogueItem>> CatalogueAsync(CancellationToken ct)
    {
        using var response = await http.GetAsync(Url("/catalogue"), ct);
        await EnsureAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<List<CatalogueItem>>(Json, ct) ?? [];
    }

    /// <summary>ADR-037: the destinations' keys for sealed answers, published by the home service (public).</summary>
    public async Task<AnswerKeys> AnswerKeysAsync(CancellationToken ct)
    {
        using var response = await http.GetAsync(Url("/answer-keys"), ct);
        await EnsureAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<AnswerKeys>(Json, ct) ?? new AnswerKeys(false, []);
    }

    public async Task SubmitAsync(IReadOnlyList<SubmissionItem> items, CancellationToken ct) =>
        await SendAsync<JsonNode>(HttpMethod.Post, "/api/traveller/submissions", new { items, consentGiven = true }, ct);

    /// <summary>ADR-051: the member countries as this home publishes them (public), for the nationality-first step.</summary>
    public async Task<List<CountryProfileView>> CountryProfilesAsync(CancellationToken ct)
    {
        using var response = await http.GetAsync(Url("/country-profiles"), ct);
        await EnsureAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<List<CountryProfileView>>(Json, ct) ?? [];
    }

    /// <summary>ADR-051: the traveller's applications, the open one first among them, each with its country lines.</summary>
    public Task<List<SubmissionView>> SubmissionsAsync(CancellationToken ct) => GetAsync<List<SubmissionView>>("/api/traveller/submissions", ct);

    /// <summary>ADR-051 decision 3: add countries to the open application; only the new countries decide.</summary>
    public async Task AddCountriesAsync(Guid submissionId, IReadOnlyList<SubmissionItem> items, CancellationToken ct) =>
        await SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/submissions/{submissionId}/countries", new { items, consentGiven = true }, ct);

    /// <summary>ADR-051 decision 4: renew the given country lines of the application at once.</summary>
    public Task RenewApplicationAsync(Guid submissionId, IReadOnlyList<Guid> applications, CancellationToken ct) =>
        SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/submissions/{submissionId}/renew", new { consentGiven = true, applications }, ct);

    /// <summary>ADR-049: whether the home country approves first, or the traveller names a primary country.</summary>
    public Task<FirstApprovalPreview> FirstApprovalAsync(CancellationToken ct) => GetAsync<FirstApprovalPreview>("/api/traveller/submissions/first-approval", ct);

    public Task<List<DraftView>> ApplicationsAsync(CancellationToken ct) => GetAsync<List<DraftView>>("/api/traveller/applications", ct);

    /// <summary>O37: the answer to an information request, with the form's answers and the requested documents.</summary>
    public Task RespondAsync(Guid id, Guid requestId, string? response, IReadOnlyDictionary<string, string>? answers, IReadOnlyList<ReplyFile>? files, CancellationToken ct) =>
        SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/applications/{id}/response", new { informationRequestId = requestId, response, answers, files }, ct);

    public Task WithdrawAsync(Guid id, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/applications/{id}/withdraw", null, ct);

    public Task ReconsiderAsync(Guid id, string grounds, CancellationToken ct) =>
        SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/applications/{id}/reconsideration", new { grounds }, ct);

    /// <summary>E-mails the transaction code for a wallet offer opened on another device (cross-device issuance).</summary>
    /// <summary>ADR-028: the combined card.</summary>
    public Task<CombinedCard> CardAsync(CancellationToken ct) => GetAsync<CombinedCard>("/api/traveller/card", ct);

    /// <summary>ADR-028: lost or replaced phone; every destination cancels wallet copies and sends a fresh offer.</summary>
    public Task ResetWalletAsync(CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Post, "/api/traveller/wallet/reset", null, ct);

    /// <summary>ADR-041: the traveller's declared trips and the destinations' pre-travel answers.</summary>
    public Task<List<TripView>> TripsAsync(CancellationToken ct) => GetAsync<List<TripView>>("/api/traveller/trips", ct);

    public Task<List<TripClearanceOption>> TripOptionsAsync(CancellationToken ct) => GetAsync<List<TripClearanceOption>>("/api/traveller/trips/options", ct);

    /// <summary>ADR-063: "Get clearance" for a trip, with a new selfie for the identity re-check.</summary>
    public Task<TripView> AddTripAsync(Guid draftId, string mode, string? carrier, string? serviceNumber, DateOnly arrivalDate, string? bookingReference,
        DateTimeOffset departureAt, string purpose, int stayDays, string faceToken, string portraitDg2, CancellationToken ct) =>
        SendAsync<TripView>(HttpMethod.Post, "/api/traveller/trips", new
        {
            draftId, mode, carrier, serviceNumber, arrivalDate = arrivalDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), bookingReference,
            departureAt, purpose, stayDays, faceToken, portraitDg2,
        }, ct);

    public Task RemoveTripAsync(Guid id, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Delete, $"/api/traveller/trips/{id}", null, ct);

    /// <summary>ADR-040: the traveller's documents not yet sent with an application.</summary>
    public Task<List<AttachmentView>> AttachmentsAsync(CancellationToken ct) => GetAsync<List<AttachmentView>>("/api/traveller/attachments", ct);

    /// <summary>ADR-040: uploads one document for one destination's service; the home checks format by content and size.</summary>
    public Task<AttachmentView> UploadAttachmentAsync(string destination, string productCode, string requirementCode, string fileName, string mediaType, byte[] content, CancellationToken ct) =>
        SendAsync<AttachmentView>(HttpMethod.Post, "/api/traveller/attachments", new { destination, productCode, requirementCode, fileName, mediaType, contentBase64 = Convert.ToBase64String(content) }, ct);

    public Task DeleteAttachmentAsync(Guid id, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Delete, $"/api/traveller/attachments/{id}", null, ct);

    public Task EmailWalletCodeAsync(Guid id, CancellationToken ct) => SendAsync<JsonNode>(HttpMethod.Post, $"/api/traveller/applications/{id}/wallet-code", null, ct);

    private static Uri Url(string path) => new(BaseUrl, path);

    private Task<T> GetAsync<T>(string path, CancellationToken ct) => SendAsync<T>(HttpMethod.Get, path, null, ct);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct, bool quiet = false)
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

            return (await response.Content.ReadFromJsonAsync<T>(Json, ct))!;
        }
    }

    private async Task<bool> RefreshAsync(bool quiet)
    {
        await _refresh.WaitAsync();
        try
        {
            if (await SecureStorage.Default.GetAsync(RefreshKey) is not { } refresh)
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

            await StoreTokensAsync(response, CancellationToken.None);
            return true;
        }
        finally
        {
            _refresh.Release();
        }
    }

    private async Task StoreTokensAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await EnsureAsync(response, ct);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(Json, ct);
        _accessToken = body?["accessToken"]?.GetValue<string>() ?? throw new HomeException("the home service returned no session", response.StatusCode);
        await SecureStorage.Default.SetAsync(RefreshKey, body["refreshToken"]?.GetValue<string>() ?? string.Empty);
    }

    private void End()
    {
        _accessToken = null;
        SecureStorage.Default.Remove(RefreshKey);
        ChipPortrait.Forget();
        SessionEnded?.Invoke(this, EventArgs.Empty);
    }

    private static async Task EnsureAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string? message = null;
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonObject>(Json, ct);
            message = problem?["detail"]?.GetValue<string>() ?? problem?["error"]?.GetValue<string>() ?? problem?["title"]?.GetValue<string>();
        }
        catch (JsonException)
        {
        }
        catch (NotSupportedException)
        {
        }

        throw new HomeException(message ?? $"the home service answered {(int)response.StatusCode}", response.StatusCode);
    }
}
