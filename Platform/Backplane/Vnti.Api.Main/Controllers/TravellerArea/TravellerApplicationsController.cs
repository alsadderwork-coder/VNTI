using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Home;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Di;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Wallet;

namespace Vnti.Api.Main.Controllers.TravellerArea;

[Route("api/traveller")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class TravellerApplicationsController : ControllerBase
{
    [HttpGet("applications")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> List([FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ListAsync(user.AccountId(), ct));
    }

    // ADR-049: each submission with its external status (the internal one stays with the countries).
    [HttpGet("submissions")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Submissions([FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SubmissionsAsync(user.AccountId(), ct));
    }

    // ADR-049: who approves first, before the traveller submits.
    [HttpGet("submissions/first-approval")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> FirstApproval([FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.FirstApprovalPreviewAsync(user.AccountId(), ct));
    }

    [HttpPost("submissions")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Submit([FromBody] SubmissionInput input, [FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SubmitAsync(user.AccountId(), input, ct));
    }

    // ADR-051 decision 3: add countries to the open application.
    [HttpPost("submissions/{id:guid}/countries")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Amend([FromRoute] Guid id, [FromBody] SubmissionInput input, [FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.AmendAsync(user.AccountId(), id, input, ct));
    }

    // ADR-083: drop an application that was not paid yet.
    [HttpPost("submissions/{id:guid}/discard")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Discard([FromRoute] Guid id, [FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        await svc.DiscardAsync(User.AccountId(), id, ct);
        return Results.NoContent();
    }

    // ADR-051 decision 4: renew the granted or expired countries of the application, all or the chosen ones.
    [HttpPost("submissions/{id:guid}/renew")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> RenewApplication([FromRoute] Guid id, [FromBody] RenewApplicationRequest input, [FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.RenewApplicationAsync(user.AccountId(), id, input.ConsentGiven, input.Applications, ct, input.TermsVersion));
    }

    [HttpPost("applications/{id:guid}/response")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Respond([FromRoute] Guid id, [FromBody] RespondRequest input, [FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        await svc.RespondAsync(user.AccountId(), id, input.InformationRequestId, input.Response, input.Answers, input.Files, ct);
        return Results.NoContent();
    }

    [HttpPost("applications/{id:guid}/withdraw")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Withdraw([FromRoute] Guid id, [FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        await svc.WithdrawAsync(user.AccountId(), id, ct);
        return Results.NoContent();
    }

    [HttpPost("applications/{id:guid}/reconsideration")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> RequestReconsideration([FromRoute] Guid id, [FromBody] ReconsiderationInput input, [FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        await svc.RequestReconsiderationAsync(user.AccountId(), id, input.Grounds, ct);
        return Results.NoContent();
    }

    // ADR-028: one-step renewal, lost device, combined card and employer.
    [HttpPost("applications/{id:guid}/renew")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Renew([FromRoute] Guid id, [FromBody] ConsentRequest input, [FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.RenewAsync(user.AccountId(), id, input.ConsentGiven, ct, input.TermsVersion));
    }

    [HttpPost("applications/{id:guid}/relink")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Relink([FromRoute] Guid id, [FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        await svc.RelinkAsync(user.AccountId(), id, ct);
        return Results.NoContent();
    }

    [HttpPost("applications/{id:guid}/wallet-code")]
    [RequiredPermission(Permissions.ProfileSelf)]
    [EnableRateLimiting(DependencyRegister.SignInRateLimit)]
    public async Task<IResult> SendTxCode([FromRoute] Guid id, [FromServices] SvcWalletSignIn svc, CancellationToken ct)
    {
        var user = User;
        await svc.SendTxCodeAsync(user.AccountId(), id, ct);
        return Results.NoContent();
    }
}
