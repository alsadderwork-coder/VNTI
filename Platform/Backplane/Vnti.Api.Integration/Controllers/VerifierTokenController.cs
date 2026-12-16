using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Di;
using Vnti.Infra.Security.Tokens;
using Vnti.Infra.Services.Authorisations;

namespace Vnti.Api.Integration.Controllers;

[ApiController]
[VntiDeployment(VntiHost.Integration, StoreKind.Node)]
public sealed class VerifierTokenController : ControllerBase
{
    // Relying-party token endpoint (RFC 7523 private_key_jwt, client credentials).
    [HttpPost("/verification/v1/token")]
    [AllowAnonymous]
    [UnitOfWork]
    [EnableRateLimiting(DependencyRegister.SignInRateLimit)]
    public async Task<IResult> Exchange([FromForm(Name = "grant_type")] string? grantType, [FromForm(Name = "client_assertion_type")] string? assertionType, [FromForm(Name = "client_assertion")] string? assertion, [FromServices] SvcVerification svc, [FromServices] SvcAccessToken tokens, CancellationToken ct)
    {
        if (grantType != "client_credentials")
        {
            return Results.BadRequest(new { error = "unsupported_grant_type" });
        }

        var (token, error) = await svc.ExchangeAsync(assertionType, assertion, ct);
        return token is null
            ? Results.Json(new { error }, statusCode: StatusCodes.Status401Unauthorized)
            : Results.Ok(new { access_token = token, token_type = "Bearer", expires_in = (int)tokens.Lifetime.TotalSeconds });
    }
}
