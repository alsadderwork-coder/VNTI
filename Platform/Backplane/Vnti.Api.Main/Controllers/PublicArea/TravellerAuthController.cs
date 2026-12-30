using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Models;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Home;
using Vnti.Core.Domain.Enums;
using Vnti.Di;
using Vnti.Infra.Services.Identity;
using SignInResult = Vnti.Infra.Services.Identity.SignInResult;

namespace Vnti.Api.Main.Controllers.PublicArea;

[Route("auth/v1")]
[ApiController]
[AllowAnonymous]
[UnitOfWork]
[EnableRateLimiting(DependencyRegister.SignInRateLimit)]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class TravellerAuthController : ControllerBase
{
    [HttpPost("platform/accept-invitation")]
    public async Task<IResult> AcceptInvitation([FromBody] AcceptInvitationRequest input, [FromServices] SvcStaffAccounts svc, CancellationToken ct) =>
        await svc.AcceptInvitationAsync(input.Email, input.Code, input.Password, ct)
            ? Results.NoContent()
            : Results.Json(new { error = "invitation code is wrong or expired" }, statusCode: StatusCodes.Status400BadRequest);

    [HttpPost("register")]
    public async Task<IResult> Register([FromBody] RegisterRequest request, [FromServices] SvcTravellerAccounts svc, CancellationToken ct)
    {
        await svc.RegisterAsync(request.Email, request.Password, request.DisplayName ?? string.Empty, request.Language, ct, request.Nationality);
        return Results.Accepted(value: new { next = "verify-email" });
    }

    [HttpPost("verify-email")]
    public async Task<IResult> VerifyEmail([FromBody] VerifyEmailRequest request, [FromServices] SvcTravellerAccounts svc, CancellationToken ct) =>
        await svc.VerifyEmailAsync(request.Email, request.Code, ct) ? Results.NoContent() : Results.BadRequest(new { error = "code not valid" });

    [HttpPost("resend-code")]
    public async Task<IResult> ResendCode([FromBody] EmailRequest request, [FromServices] SvcTravellerAccounts svc, CancellationToken ct)
    {
        await svc.ResendCodeAsync(request.Email, ct);
        return Results.Accepted();
    }

    // ADR-063 (walkthrough item 1): the same answer whether or not the address has an account.
    [HttpPost("forgot-password")]
    public async Task<IResult> ForgotPassword([FromBody] ForgotPasswordRequest request, [FromServices] SvcTravellerAccounts svc, CancellationToken ct)
    {
        await svc.ForgotPasswordAsync(request.Email, ct);
        return Results.Accepted();
    }

    [HttpPost("reset-password")]
    public async Task<IResult> ResetPassword([FromBody] ResetPasswordRequest request, [FromServices] SvcTravellerAccounts svc, CancellationToken ct) =>
        await svc.ResetPasswordAsync(request.Email, request.Code, request.Password, ct)
            ? Results.NoContent()
            : Results.Json(new { error = "the code is wrong or expired" }, statusCode: StatusCodes.Status400BadRequest);

    [HttpPost("login")]
    public async Task<IResult> Login([FromBody] SignInRequest request, [FromKeyedServices(DependencyRegister.VaultStoreKey)] SvcAccountAuth svc, [FromServices] UnknownAddressLimit unknown, CancellationToken ct)
    {
        // ADR-096: a sign-in tells whether an address has an account, so one internet address may ask about few unknown ones.
        var from = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (unknown.Reached(from))
        {
            return Results.StatusCode(StatusCodes.Status429TooManyRequests);
        }

        var result = await svc.SignInAsync(request.Email, request.Password, AccountKind.Traveller, ct, remember: request.Remember);
        if (result.Code == SignInResult.NotRegistered)
        {
            unknown.Count(from);
        }

        return ApiPipeline.ToSignInResponse(result);
    }

    [HttpPost("refresh")]
    public async Task<IResult> Refresh([FromBody] RefreshRequest request, [FromKeyedServices(DependencyRegister.VaultStoreKey)] SvcAccountAuth svc, CancellationToken ct) =>
        ApiPipeline.ToSignInResponse(await svc.RefreshAsync(request.RefreshToken, ct));

    [HttpPost("logout")]
    public async Task<IResult> Logout([FromBody] RefreshRequest request, [FromKeyedServices(DependencyRegister.VaultStoreKey)] SvcAccountAuth svc, CancellationToken ct)
    {
        await svc.SignOutAsync(request.RefreshToken, ct);
        return Results.NoContent();
    }

    // Platform staff accounts (home store).
    [HttpPost("platform/login")]
    public async Task<IResult> SignInActionLogin([FromBody] SignInRequest request, [FromServices] SvcAccountAuth svc, CancellationToken ct) =>
        ApiPipeline.ToSignInResponse(await svc.SignInAsync(request.Email, request.Password, AccountKind.Platform, ct));

    [HttpPost("platform/refresh")]
    public async Task<IResult> RefreshRefresh([FromBody] RefreshRequest request, [FromServices] SvcAccountAuth svc, CancellationToken ct) =>
        ApiPipeline.ToSignInResponse(await svc.RefreshAsync(request.RefreshToken, ct));
}
