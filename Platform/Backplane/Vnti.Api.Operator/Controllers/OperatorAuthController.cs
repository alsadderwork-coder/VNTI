using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Di;
using Vnti.Infra.Services.Identity;

namespace Vnti.Api.Operator.Controllers;

public sealed record OperatorSignInRequest(string Email, string Password);

public sealed record OperatorRefreshRequest(string RefreshToken);

/// <summary>Operator staff sign-in (AccountKind.Platform accounts of the operator database).</summary>
[Route("auth/v1")]
[ApiController]
[AllowAnonymous]
[UnitOfWork]
[EnableRateLimiting(DependencyRegister.SignInRateLimit)]
[VntiDeployment(VntiHost.Main, StoreKind.Operator)]
public sealed class OperatorAuthController : ControllerBase
{
    [HttpPost("login")]
    public async Task<IResult> Login([FromBody] OperatorSignInRequest request, [FromServices] SvcAccountAuth svc, CancellationToken ct) =>
        ApiPipeline.ToSignInResponse(await svc.SignInAsync(request.Email, request.Password, AccountKind.Platform, ct, HttpContext.Connection.RemoteIpAddress));

    [HttpPost("refresh")]
    public async Task<IResult> Refresh([FromBody] OperatorRefreshRequest request, [FromServices] SvcAccountAuth svc, CancellationToken ct) =>
        ApiPipeline.ToSignInResponse(await svc.RefreshAsync(request.RefreshToken, ct));

    [HttpPost("logout")]
    public async Task<IResult> Logout([FromBody] OperatorRefreshRequest request, [FromServices] SvcAccountAuth svc, CancellationToken ct)
    {
        await svc.SignOutAsync(request.RefreshToken, ct);
        return Results.NoContent();
    }
}
