using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Models;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Node;
using Vnti.Core.Domain.Enums;
using Vnti.Di;
using Vnti.Infra.Services.Identity;

namespace Vnti.Api.Main.Controllers.PublicArea;

[Route("auth/v1")]
[ApiController]
[AllowAnonymous]
[UnitOfWork]
[EnableRateLimiting(DependencyRegister.SignInRateLimit)]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class StaffAuthController : ControllerBase
{
    [HttpPost("accept-invitation")]
    public async Task<IResult> AcceptInvitation([FromBody] AcceptInvitationRequest input, [FromServices] SvcStaffAccounts svc, CancellationToken ct) =>
        await svc.AcceptInvitationAsync(input.Email, input.Code, input.Password, ct)
            ? Results.NoContent()
            : Results.Json(new { error = "invitation code is wrong or expired" }, statusCode: StatusCodes.Status400BadRequest);

    // ADR-063 (walkthrough item 1): the same answer whether or not the address has an account.
    [HttpPost("forgot-password")]
    public async Task<IResult> ForgotPassword([FromBody] ForgotPasswordRequest request, [FromServices] SvcStaffAccounts svc, CancellationToken ct)
    {
        await svc.ForgotPasswordAsync(request.Email, ct);
        return Results.Accepted();
    }

    [HttpPost("reset-password")]
    public async Task<IResult> ResetPassword([FromBody] ResetPasswordRequest request, [FromServices] SvcStaffAccounts svc, CancellationToken ct) =>
        await svc.ResetPasswordAsync(request.Email, request.Code, request.Password, ct)
            ? Results.NoContent()
            : Results.Json(new { error = "the code is wrong or expired" }, statusCode: StatusCodes.Status400BadRequest);

    [HttpPost("login")]
    public async Task<IResult> Login([FromBody] SignInRequest request, [FromServices] SvcAccountAuth svc, CancellationToken ct) =>
        ApiPipeline.ToSignInResponse(await svc.SignInAsync(request.Email, request.Password, AccountKind.Officer, ct, HttpContext.Connection.RemoteIpAddress));

    [HttpPost("refresh")]
    public async Task<IResult> Refresh([FromBody] RefreshRequest request, [FromServices] SvcAccountAuth svc, CancellationToken ct) =>
        ApiPipeline.ToSignInResponse(await svc.RefreshAsync(request.RefreshToken, ct));

    [HttpPost("logout")]
    public async Task<IResult> Logout([FromBody] RefreshRequest request, [FromServices] SvcAccountAuth svc, CancellationToken ct)
    {
        await svc.SignOutAsync(request.RefreshToken, ct);
        return Results.NoContent();
    }
}
