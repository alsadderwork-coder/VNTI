using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Wallet;

namespace Vnti.Api.Main.Controllers.TravellerArea;

[Route("api/traveller")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class TravellerWalletController : ControllerBase
{
    [HttpPost("wallet/reset")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> ResetWallet([FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(new { destinations = await svc.ResetWalletAsync(user.AccountId(), ct) });
    }

    // ADR-027: the traveller approves a wallet's authorisation request at a destination node.
    [HttpPost("wallet/approve")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Approve([FromBody] WalletApproval input, [FromServices] SvcWalletSignIn svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ApproveAsync(user.AccountId(), input, ct));
    }
}
