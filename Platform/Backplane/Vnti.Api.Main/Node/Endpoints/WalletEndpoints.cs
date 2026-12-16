using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Contracts.Credentials;
using Vnti.Di;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;

namespace Vnti.Api.Main.Node.Endpoints;

/// <summary>
/// OpenID4VCI 1.0 issuance with the HAIP 1.0 profile, SD-JWT VC issuer metadata and the Token Status List
/// (ADR-026, ADR-027). Anonymous at the HTTP layer: the wallet authenticates with its client attestation, the
/// code, the DPoP-bound access token and its key proof.
/// Protocol errors are returned (not thrown) so the audit entry and nonce use are committed.
/// </summary>
public static class WalletEndpoints
{
    public static void MapWalletIssuance(this IEndpointRouteBuilder app)
    {
        app.MapGet("/.well-known/openid-credential-issuer", (SvcWalletIssuance svc) => Results.Json(svc.IssuerMetadata())).AllowAnonymous();
        app.MapGet("/.well-known/oauth-authorization-server", (SvcWalletIssuance svc) => Results.Json(svc.AuthorizationServerMetadata())).AllowAnonymous();
        app.MapGet("/.well-known/jwt-vc-issuer", (SvcWalletIssuance svc) => Results.Json(svc.JwtVcIssuerMetadata())).AllowAnonymous();

        app.MapPost(SvcWalletIssuance.ParPath, async (HttpContext http, SvcWalletIssuance svc, CancellationToken ct) =>
        {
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
        }).AllowAnonymous().DisableAntiforgery().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);

        // The browser leg: the wallet opens this in a browser tab, the node sends it on to the home service sign-in page.
        app.MapGet(SvcWalletIssuance.AuthorizePath, async ([FromQuery(Name = "client_id")] string? clientId, [FromQuery(Name = "request_uri")] string? requestUri, SvcWalletIssuance svc, HttpContext http, CancellationToken ct) =>
        {
            NoStore(http);
            try
            {
                return Results.Redirect(await svc.AuthorizeAsync(clientId, requestUri, ct));
            }
            catch (CredentialException e)
            {
                return Results.Json(new { error = e.Code, error_description = e.Message }, statusCode: StatusCodes.Status400BadRequest);
            }
        }).AllowAnonymous().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);

        app.MapGet(SvcWalletIssuance.HomeCallbackPath, async ([FromQuery(Name = "request")] string? request, [FromQuery(Name = "assertion")] string? assertion, SvcWalletIssuance svc, HttpContext http, CancellationToken ct) =>
        {
            NoStore(http);
            try
            {
                return Results.Redirect(await svc.CompleteHomeSignInAsync(request, assertion, ct));
            }
            catch (CredentialException e)
            {
                return Results.Json(new { error = e.Code, error_description = e.Message }, statusCode: StatusCodes.Status400BadRequest);
            }
        }).AllowAnonymous().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);

        app.MapPost(SvcWalletIssuance.TokenPath, async (HttpContext http, SvcWalletIssuance svc, CancellationToken ct) =>
        {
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
        }).AllowAnonymous().DisableAntiforgery().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);

        app.MapPost(SvcWalletIssuance.NoncePath, async (SvcWalletIssuance svc, HttpContext http, CancellationToken ct) =>
        {
            NoStore(http);
            http.Response.Headers[Dpop.NonceHeader] = svc.DpopNonce();
            return Results.Ok(new { c_nonce = await svc.NonceAsync(ct) });
        }).AllowAnonymous().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);

        // RFC 9449 section 7: the access token comes as "Authorization: DPoP <token>" with a proof carrying ath.
        app.MapPost(SvcWalletIssuance.CredentialPath, async (WalletCredentialRequest request, SvcWalletIssuance svc, HttpContext http, CancellationToken ct) =>
        {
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
        }).AllowAnonymous().WithUnitOfWork();

        // OpenID4VP 1.0 response URI (direct_post, application/x-www-form-urlencoded). No redirect_uri is
        // returned: the request is cross-device and the verifier reads the outcome from its own API.
        app.MapPost(SvcPresentations.ResponsePath, async ([FromForm(Name = "response")] string? response, [FromForm(Name = "state")] string? state, [FromForm(Name = "vp_token")] string? vpToken, [FromForm(Name = "error")] string? error, SvcPresentations svc, HttpContext http, CancellationToken ct) =>
        {
            NoStore(http);
            return await svc.RespondAsync(response, state, vpToken, error, ct) is { } failure ? Error(failure) : Results.Json(new { });
        }).AllowAnonymous().DisableAntiforgery().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);

        // ADR-027: the signed request object by reference (RFC 9101, OpenID4VP 1.0 section 5.10), GET.
        app.MapGet(SvcPresentations.RequestPath + "/{id}", async (string id, SvcPresentations svc, HttpContext http, CancellationToken ct) =>
        {
            NoStore(http);
            return await svc.RequestObjectAsync(id, ct) is { } jwt ? Results.Text(jwt, Openid4Vp.RequestObjectMediaType) : Results.NotFound();
        }).AllowAnonymous().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);

        // draft-ietf-oauth-status-list section 8.1: served to anyone, signed, cacheable for its ttl.
        app.MapGet(CredentialSigner.StatusListPath, async (SvcWalletIssuance svc, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = $"public, max-age={(int)SvcWalletIssuance.StatusListTimeToLive.TotalSeconds}";
            return Results.Text(await svc.StatusListAsync(ct), CredentialProtocol.StatusListMediaType);
        }).AllowAnonymous().WithUnitOfWork();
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
