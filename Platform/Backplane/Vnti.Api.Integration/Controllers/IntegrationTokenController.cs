using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Di;
using Vnti.Infra.Services.Identity;

namespace Vnti.Api.Integration.Controllers;

[ApiController]
[VntiDeployment(VntiHost.Integration, StoreKind.Node)]
public sealed class IntegrationTokenController : ControllerBase
{
    // ADR-039, ADR-047: a token for an outside system or another member country: client credentials and a one-time TOTP
    // code, refused outside the client's networks.
    [HttpPost("/integration/v1/token")]
    [AllowAnonymous]
    [UnitOfWork]
    [EnableRateLimiting(DependencyRegister.SignInRateLimit)]
    public async Task<IResult> Token([FromServices] SvcIntegrationClients clients, CancellationToken ct)
    {
        var http = HttpContext;
        var (grantType, clientId, secret, totp) = await IntegrationTokenRequest.ReadAsync(http.Request, ct);
        if (grantType != "client_credentials")
        {
            return Results.BadRequest(new { error = "unsupported_grant_type" });
        }

        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(secret))
        {
            return Results.BadRequest(new { error = "invalid_request" });
        }

        if (string.IsNullOrWhiteSpace(totp))
        {
            return Results.BadRequest(new { error = "invalid_request", error_description = "send the current TOTP code as 'totp'" });
        }

        var token = await clients.TokenAsync(clientId, secret, totp.Trim(), http.Connection.RemoteIpAddress, ct);
        return token is null
            ? Results.Json(new { error = "invalid_client" }, statusCode: StatusCodes.Status401Unauthorized)
            : Results.Ok(new { access_token = token.AccessToken, token_type = "Bearer", expires_in = token.ExpiresInSeconds, scope = string.Join(' ', token.Scopes) });
    }
}
