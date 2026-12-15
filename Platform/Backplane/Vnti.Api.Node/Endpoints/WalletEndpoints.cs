using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Credentials;
using Vnti.Di;
using Vnti.Infra.Services.Node;

namespace Vnti.Api.Node.Endpoints;

/// <summary>
/// OpenID4VCI 1.0 issuance, SD-JWT VC issuer metadata and the Token Status List (ADR-026). All anonymous:
/// the wallet authenticates with the pre-authorised code, then the access token, then its key proof.
/// Protocol errors are returned (not thrown) so the audit entry and nonce use are committed.
/// </summary>
public static class WalletEndpoints
{
    public static void MapWalletIssuance(this IEndpointRouteBuilder app)
    {
        app.MapGet("/.well-known/openid-credential-issuer", (SvcWalletIssuance svc) => Results.Json(svc.IssuerMetadata())).AllowAnonymous();
        app.MapGet("/.well-known/oauth-authorization-server", (SvcWalletIssuance svc) => Results.Json(svc.AuthorizationServerMetadata())).AllowAnonymous();
        app.MapGet("/.well-known/jwt-vc-issuer", (SvcWalletIssuance svc) => Results.Json(svc.JwtVcIssuerMetadata())).AllowAnonymous();

        app.MapPost("/oid4vci/token", async ([FromForm(Name = "grant_type")] string? grantType, [FromForm(Name = "pre-authorized_code")] string? code, SvcWalletIssuance svc, HttpContext http, CancellationToken ct) =>
        {
            NoStore(http);
            try
            {
                var token = await svc.TokenAsync(grantType, code, ct);
                return Results.Ok(new { access_token = token.AccessToken, token_type = "Bearer", expires_in = token.ExpiresIn });
            }
            catch (CredentialException e)
            {
                return Error(e);
            }
        }).AllowAnonymous().DisableAntiforgery().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);

        app.MapPost("/oid4vci/nonce", async (SvcWalletIssuance svc, HttpContext http, CancellationToken ct) =>
        {
            NoStore(http);
            return Results.Ok(new { c_nonce = await svc.NonceAsync(ct) });
        }).AllowAnonymous().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);

        app.MapPost("/oid4vci/credential", async (WalletCredentialRequest request, SvcWalletIssuance svc, HttpContext http, CancellationToken ct) =>
        {
            NoStore(http);
            var authorization = http.Request.Headers.Authorization.ToString();
            var token = authorization.StartsWith("Bearer ", StringComparison.Ordinal) ? authorization["Bearer ".Length..].Trim() : null;
            try
            {
                var credential = await svc.IssueAsync(token, request, ct);
                return Results.Ok(new { credentials = new[] { new { credential } } });
            }
            catch (CredentialException e) when (e.Code == "invalid_token")
            {
                http.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
                return Results.Json(new { error = e.Code, error_description = e.Message }, statusCode: StatusCodes.Status401Unauthorized);
            }
            catch (CredentialException e)
            {
                return Error(e);
            }
        }).AllowAnonymous().WithUnitOfWork();

        // OpenID4VP 1.0 response URI (direct_post, application/x-www-form-urlencoded). No redirect_uri is
        // returned: the request is cross-device and the verifier reads the outcome from its own API.
        app.MapPost(SvcPresentations.ResponsePath, async ([FromForm(Name = "state")] string? state, [FromForm(Name = "vp_token")] string? vpToken, [FromForm(Name = "error")] string? error, SvcPresentations svc, HttpContext http, CancellationToken ct) =>
        {
            NoStore(http);
            return await svc.RespondAsync(state, vpToken, error, ct) is { } failure ? Error(failure) : Results.Json(new { });
        }).AllowAnonymous().DisableAntiforgery().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);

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
}
