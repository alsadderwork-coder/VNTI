using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Contracts.Credentials;
using Vnti.Core.Domain.Enums;
using Vnti.Di;
using Vnti.Infra.Services.Wallet;

namespace Vnti.Api.Main.Controllers.PublicArea;

[ApiController]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class WalletIssuanceController : ControllerBase
{
    [HttpGet("/.well-known/openid-credential-issuer")]
    [AllowAnonymous]
    public IResult CredentialIssuerMetadata([FromServices] SvcWalletIssuance svc) =>
        Results.Json(svc.IssuerMetadata());

    [HttpGet("/.well-known/oauth-authorization-server")]
    [AllowAnonymous]
    public IResult AuthorizationServerMetadata([FromServices] SvcWalletIssuance svc) =>
        Results.Json(svc.AuthorizationServerMetadata());

    [HttpGet("/.well-known/jwt-vc-issuer")]
    [AllowAnonymous]
    public IResult JwtVcIssuerMetadata([FromServices] SvcWalletIssuance svc) =>
        Results.Json(svc.JwtVcIssuerMetadata());

    [HttpPost(SvcWalletIssuance.ParPath)]
    [AllowAnonymous]
    [UnitOfWork]
    [EnableRateLimiting(DependencyRegister.SignInRateLimit)]
    public async Task<IResult> PushAuthorizationRequest([FromServices] SvcWalletIssuance svc, CancellationToken ct)
    {
        var http = HttpContext;
        NoStore(http);
        var form = await http.Request.ReadFormAsync(ct);
        var request = new WalletParRequest(Field(form, "response_type"), Field(form, "client_id"), Field(form, "redirect_uri"), Field(form, "code_challenge"), Field(form, "code_challenge_method"), Field(form, "scope"), Field(form, "issuer_state"), Field(form, "state"), Field(form, "dpop_jkt"), Field(form, "home_country"));
        try
        {
            var result = await svc.PushAuthorizationRequestAsync(request, Headers(http), ct);
            return Results.Json(new { request_uri = result.RequestUri, expires_in = result.ExpiresIn }, statusCode: StatusCodes.Status201Created);
        }
        catch (CredentialException e)
        {
            return Error(http, svc, e);
        }
    }

    // The browser leg: the wallet opens this in a browser tab, the node sends it on to the home service sign-in page.
    [HttpGet(SvcWalletIssuance.AuthorizePath)]
    [AllowAnonymous]
    [UnitOfWork]
    [EnableRateLimiting(DependencyRegister.SignInRateLimit)]
    public async Task<IResult> Authorize([FromQuery(Name = "client_id")] string? clientId, [FromQuery(Name = "request_uri")] string? requestUri, [FromServices] SvcWalletIssuance svc, CancellationToken ct)
    {
        var http = HttpContext;
        NoStore(http);
        try
        {
            return Results.Redirect(await svc.AuthorizeAsync(clientId, requestUri, ct));
        }
        catch (CredentialException e)
        {
            return Results.Json(new { error = e.Code, error_description = e.Message }, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    [HttpGet(SvcWalletIssuance.HomeCallbackPath)]
    [AllowAnonymous]
    [UnitOfWork]
    [EnableRateLimiting(DependencyRegister.SignInRateLimit)]
    public async Task<IResult> CompleteHomeSignIn([FromQuery(Name = "request")] string? request, [FromQuery(Name = "assertion")] string? assertion, [FromServices] SvcWalletIssuance svc, CancellationToken ct)
    {
        var http = HttpContext;
        NoStore(http);
        try
        {
            return Results.Redirect(await svc.CompleteHomeSignInAsync(request, assertion, ct));
        }
        catch (CredentialException e)
        {
            return Results.Json(new { error = e.Code, error_description = e.Message }, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    [HttpPost(SvcWalletIssuance.TokenPath)]
    [AllowAnonymous]
    [UnitOfWork]
    [EnableRateLimiting(DependencyRegister.SignInRateLimit)]
    public async Task<IResult> Token([FromServices] SvcWalletIssuance svc, CancellationToken ct)
    {
        var http = HttpContext;
        NoStore(http);
        var form = await http.Request.ReadFormAsync(ct);
        var request = new WalletTokenRequest(Field(form, "grant_type"), Field(form, "pre-authorized_code"), Field(form, "tx_code"), Field(form, "code"), Field(form, "redirect_uri"), Field(form, "code_verifier"), Field(form, "client_id"));
        try
        {
            var token = await svc.TokenAsync(request, Headers(http), ct);
            http.Response.Headers[Dpop.NonceHeader] = svc.DpopNonce();
            return Results.Ok(new { access_token = token.AccessToken, token_type = Dpop.TokenType, expires_in = token.ExpiresIn });
        }
        catch (CredentialException e)
        {
            return Error(http, svc, e);
        }
    }

    [HttpPost(SvcWalletIssuance.NoncePath)]
    [AllowAnonymous]
    [UnitOfWork]
    [EnableRateLimiting(DependencyRegister.SignInRateLimit)]
    public async Task<IResult> Nonce([FromServices] SvcWalletIssuance svc, CancellationToken ct)
    {
        var http = HttpContext;
        NoStore(http);
        http.Response.Headers[Dpop.NonceHeader] = svc.DpopNonce();
        return Results.Ok(new { c_nonce = await svc.NonceAsync(ct) });
    }

    // RFC 9449 section 7: the access token comes as "Authorization: DPoP <token>" with a proof carrying ath.
    [HttpPost(SvcWalletIssuance.CredentialPath)]
    [AllowAnonymous]
    [UnitOfWork]
    public async Task<IResult> Issue([FromBody] WalletCredentialRequest request, [FromServices] SvcWalletIssuance svc, CancellationToken ct)
    {
        var http = HttpContext;
        NoStore(http);
        var authorization = http.Request.Headers.Authorization.ToString();
        var prefix = Dpop.TokenType + " ";
        var token = authorization.StartsWith(prefix, StringComparison.Ordinal) ? authorization[prefix.Length..].Trim() : null;
        try
        {
            var credential = await svc.IssueAsync(token, Headers(http), request, ct);
            http.Response.Headers[Dpop.NonceHeader] = svc.DpopNonce();
            return Results.Ok(new { credentials = new[] { new { credential } } });
        }
        catch (CredentialException e) when (e.Code is "invalid_token" or Dpop.UseNonceError or Dpop.InvalidProofError)
        {
            http.Response.Headers[Dpop.NonceHeader] = svc.DpopNonce();
            http.Response.Headers.WWWAuthenticate = $"DPoP error=\"{e.Code}\", algs=\"ES256\"";
            return Results.Json(new { error = e.Code, error_description = e.Message }, statusCode: StatusCodes.Status401Unauthorized);
        }
        catch (CredentialException e)
        {
            return Error(http, svc, e);
        }
    }

    // OpenID4VP 1.0 response URI (direct_post, application/x-www-form-urlencoded). No redirect_uri is
    // returned: the request is cross-device and the verifier reads the outcome from its own API.
    [HttpPost(SvcPresentations.ResponsePath)]
    [AllowAnonymous]
    [UnitOfWork]
    [EnableRateLimiting(DependencyRegister.SignInRateLimit)]
    public async Task<IResult> Respond([FromForm(Name = "response")] string? response, [FromForm(Name = "state")] string? state, [FromForm(Name = "vp_token")] string? vpToken, [FromForm(Name = "error")] string? error, [FromServices] SvcPresentations svc, CancellationToken ct)
    {
        var http = HttpContext;
        NoStore(http);
        return await svc.RespondAsync(response, state, vpToken, error, ct) is { } failure ? Error(failure) : Results.Json(new { });
    }

    // ADR-027: the signed request object by reference (RFC 9101, OpenID4VP 1.0 section 5.10), GET.
    [HttpGet(SvcPresentations.RequestPath + "/{id}")]
    [AllowAnonymous]
    [UnitOfWork]
    [EnableRateLimiting(DependencyRegister.SignInRateLimit)]
    public async Task<IResult> RequestObject([FromRoute] string id, [FromServices] SvcPresentations svc, CancellationToken ct)
    {
        var http = HttpContext;
        NoStore(http);
        return await svc.RequestObjectAsync(id, ct) is { } jwt ? Results.Text(jwt, Openid4Vp.RequestObjectMediaType) : Results.NotFound();
    }

    // draft-ietf-oauth-status-list section 8.1: served to anyone, signed, cacheable for its ttl.
    [HttpGet(CredentialSigner.StatusListPath)]
    [AllowAnonymous]
    [UnitOfWork]
    public async Task<IResult> StatusList([FromServices] SvcWalletIssuance svc, CancellationToken ct)
    {
        var http = HttpContext;
        http.Response.Headers.CacheControl = $"public, max-age={(int)SvcWalletIssuance.StatusListTimeToLive.TotalSeconds}";
        return Results.Text(await svc.StatusListAsync(ct), CredentialProtocol.StatusListMediaType);
    }

    private static void NoStore(HttpContext http) => http.Response.Headers.CacheControl = "no-store";

    private static IResult Error(CredentialException e) =>
        Results.Json(new { error = e.Code, error_description = e.Message }, statusCode: StatusCodes.Status400BadRequest);

    /// <summary>Token and PAR errors (RFC 6749 section 5.2): invalid_client is 401; every error carries a fresh DPoP nonce (RFC 9449 section 8).</summary>
    private static IResult Error(HttpContext http, SvcWalletIssuance svc, CredentialException e)
    {
        http.Response.Headers[Dpop.NonceHeader] = svc.DpopNonce();
        return Results.Json(new { error = e.Code, error_description = e.Message }, statusCode: e.Code == "invalid_client" ? StatusCodes.Status401Unauthorized : StatusCodes.Status400BadRequest);
    }

    private static WalletRequestHeaders Headers(HttpContext http) => new(
        Single(http, Dpop.Header),
        Single(http, ClientAttestation.Header),
        Single(http, ClientAttestation.PopHeader));

    private static string? Single(HttpContext http, string name) => http.Request.Headers.TryGetValue(name, out var values) ? values.Count == 1 ? values[0] : string.Join(',', values.ToArray()) : null;

    private static string? Field(IFormCollection form, string name) => form.TryGetValue(name, out var value) && value.Count == 1 ? value[0] : null;
}
