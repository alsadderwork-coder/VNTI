using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vnti.OpsConsole.Services;

public sealed record SignedInAccount(Guid Id, string Email, string DisplayName, string Role);

public sealed record TokenResponse(string AccessToken, string RefreshToken, int ExpiresIn, SignedInAccount? Account);

public sealed record DuplicateParty(Guid TravellerId, string Status, string? Name, DateOnly? DateOfBirth, string? Nationality);

public sealed record DuplicateCase(Guid Id, decimal Score, string Status, DateTimeOffset CreatedAt, DuplicateParty Traveller, DuplicateParty Candidate, string? ProposedBy, string? ProposedReason, string? ResolvedBy, string? Reason);

public sealed record PersonalDetails(string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality);

public sealed record DataRequestCase(Guid Id, Guid TravellerId, string Kind, string Status, string Reason, PersonalDetails? Current, PersonalDetails? Proposed, DateTimeOffset CreatedAt, string? DecidedBy, string? DecisionNote);

public sealed record ContinuityDocument(Guid Id, string DocumentType, string IssuingCountry, string NumberMasked, DateOnly ExpiresOn, string Status, string ChipStatus, DateTimeOffset AddedAt);

public sealed record AdapterInfo(string Id, string Name, string Direction, IReadOnlyList<string> Operations, IReadOnlyList<string> ProcessingLocations, int TimeoutSeconds);

public sealed record AdapterHealthInfo(string AdapterId, string State, int Succeeded24h, int Failed24h, decimal? AvailabilityPercent24h, int ConsecutiveFailures, DateTimeOffset? LastSuccessAt, DateTimeOffset? LastFailureAt, string? LastError);

public sealed record ContinuityCase(Guid Id, Guid TravellerId, string Change, string Status, string Reason, PersonalDetails? Current, PersonalDetails? Proposed, ContinuityDocument? Document, IReadOnlyList<string> Findings, DateTimeOffset CreatedAt, string? ResolvedBy, string? DecisionNote);

public sealed record ChainVerification(bool IsIntact, long EventsChecked, long? FirstBrokenSequence, string? Problem);

public sealed record AuditVerification(ChainVerification Home, ChainVerification Vault);

public sealed record TrustAnchor(
    Guid Id, string IssuingCountry, string Subject, string Thumbprint, DateTimeOffset NotBefore, DateTimeOffset NotAfter, string Source, string Status,
    string ImportedBy, DateTimeOffset ImportedAt, string? ApprovedBy, DateTimeOffset? ApprovedAt, DateTimeOffset? CrlThisUpdate, DateTimeOffset? CrlNextUpdate, int RevokedCount);

public sealed record StaffAccount(Guid Id, string Email, string DisplayName, string Role, bool Active, bool InvitationPending, bool Locked, DateTimeOffset CreatedAt);

public static class Roles
{
    public const string Reviewer = "platform-reviewer";
    public const string Admin = "platform-admin";

    public static string Label(string role) => role switch
    {
        Reviewer => "Platform reviewer",
        Admin => "Platform administrator",
        _ => role,
    };
}

public sealed class HomeApiException(HttpStatusCode status, string message) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
}

/// <summary>
/// Backend-for-frontend session against the Platform Home (ADR-020): the access and refresh tokens
/// live in HttpOnly, SameSite=Strict cookies and are only used server side. An expired access token
/// is refreshed once. Works only during static SSR, where the HttpContext is the browser request.
/// </summary>
public sealed class HomeSession(HttpClient http, IHttpContextAccessor accessor, IConfiguration configuration)
{
    private const string AccessCookie = "ops_at";
    private const string RefreshCookie = "ops_rt";
    private const string AccountCookie = "ops_who";

    private const string Unreachable = "The Platform Home is not reachable. Try again shortly.";

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private HttpContext Context => accessor.HttpContext ?? throw new InvalidOperationException("No HTTP request.");

    public SignedInAccount? Account
    {
        get
        {
            var raw = Context.Request.Cookies[AccountCookie];
            if (raw is null || Context.Request.Cookies[RefreshCookie] is null)
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<SignedInAccount>(Convert.FromBase64String(raw), Json);
            }
            catch (FormatException)
            {
                return null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    public async Task<string?> SignInAsync(string email, string password, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync("/auth/v1/platform/login", new { email, password }, Json, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return Unreachable;
        }

        using var _ = response;
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            return "Too many attempts. Wait a minute.";
        }

        if (!response.IsSuccessStatusCode)
        {
            return "Sign-in failed.";
        }

        var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>(Json, cancellationToken);
        if (tokens?.Account?.Role is not (Roles.Reviewer or Roles.Admin))
        {
            return "This console is for platform staff.";
        }

        Store(tokens);
        return null;
    }

    /// <summary>Accepts a staff invitation; returns an error message, or null when the password is set.</summary>
    public async Task<string?> AcceptInvitationAsync(string email, string code, string password, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync("/auth/v1/platform/accept-invitation", new { email, code, password }, Json, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return Unreachable;
        }

        using var _ = response;
        return response.IsSuccessStatusCode ? null
            : response.StatusCode == HttpStatusCode.TooManyRequests ? "Too many attempts. Wait a minute."
            : await ReadProblemAsync(response, cancellationToken);
    }

    public void SignOut()
    {
        foreach (var name in new[] { AccessCookie, RefreshCookie, AccountCookie })
        {
            Context.Response.Cookies.Delete(name);
        }
    }

    public async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, path), cancellationToken);
        return (await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken))!;
    }

    public async Task PostAsync(string path, object body, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body, options: Json) }, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> create, CancellationToken cancellationToken)
    {
        var token = Context.Request.Cookies[AccessCookie] ?? await RefreshAsync(cancellationToken);
        var response = await SendWithTokenAsync(create, token, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized && token is not null)
        {
            response.Dispose();
            token = await RefreshAsync(cancellationToken);
            response = await SendWithTokenAsync(create, token, cancellationToken);
        }

        if (!response.IsSuccessStatusCode)
        {
            var status = response.StatusCode;
            var detail = await ReadProblemAsync(response, cancellationToken);
            response.Dispose();
            throw new HomeApiException(status, detail);
        }

        return response;
    }

    private async Task<HttpResponseMessage> SendWithTokenAsync(Func<HttpRequestMessage> create, string? token, CancellationToken cancellationToken)
    {
        using var request = create();
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        try
        {
            return await http.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException)
        {
            throw new HomeApiException(HttpStatusCode.ServiceUnavailable, Unreachable);
        }
    }

    private async Task<string?> RefreshAsync(CancellationToken cancellationToken)
    {
        var refreshToken = Context.Request.Cookies[RefreshCookie];
        if (refreshToken is null)
        {
            return null;
        }

        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync("/auth/v1/platform/refresh", new { refreshToken }, Json, cancellationToken);
        }
        catch (HttpRequestException)
        {
            throw new HomeApiException(HttpStatusCode.ServiceUnavailable, Unreachable);
        }

        using var _ = response;
        if (!response.IsSuccessStatusCode)
        {
            SignOut();
            return null;
        }

        var tokens = (await response.Content.ReadFromJsonAsync<TokenResponse>(Json, cancellationToken))!;
        Store(tokens);
        return tokens.AccessToken;
    }

    private void Store(TokenResponse tokens)
    {
        var secure = configuration.GetValue("Console:SecureCookies", false);
        CookieOptions Options(TimeSpan maxAge) => new() { HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = secure, MaxAge = maxAge, Path = "/" };
        Context.Response.Cookies.Append(AccessCookie, tokens.AccessToken, Options(TimeSpan.FromSeconds(tokens.ExpiresIn)));
        Context.Response.Cookies.Append(RefreshCookie, tokens.RefreshToken, Options(TimeSpan.FromHours(12)));
        if (tokens.Account is not null)
        {
            Context.Response.Cookies.Append(AccountCookie, Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(tokens.Account, Json)), Options(TimeSpan.FromHours(12)));
        }
    }

    private static async Task<string> ReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            foreach (var name in new[] { "detail", "error", "title" })
            {
                if (document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                {
                    return value.GetString()!;
                }
            }
        }
        catch (JsonException)
        {
            // Not a problem document.
        }

        return response.ReasonPhrase ?? "Request failed.";
    }
}
