using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Cards;
using Vnti.Infra.Services.Travellers;

namespace Vnti.Api.Main.Controllers.TravellerArea;

[Route("api/traveller")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class TravellerCardController : ControllerBase
{
    // ADR-035: the wallet card adds the home-issued card number and the physical print orders, read fresh from the bureau.
    [HttpGet("card")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Card([FromServices] SvcSubmissions svc, [FromServices] SvcProfile profiles, [FromServices] SvcCards cards, CancellationToken ct)
    {
        var user = User;
        var combined = await svc.CardAsync(user.AccountId(), ct);
        var travellerId = (await profiles.GetTravellerAsync(user.AccountId(), ct)).Id;
        await cards.RefreshOrdersAsync(travellerId, ct);
        return Results.Ok(combined with { Card = await cards.ViewAsync(travellerId, ct) });
    }

    // ADR-082: a printed card, to the address given with the order.
    [HttpPost("card/orders")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Order([FromBody] CardOrderBody body, [FromServices] SvcCards cards, CancellationToken ct) =>
        Results.Ok(await cards.OrderAsync(User.AccountId(), body.Delivery, ct));

    // ADR-082: the link that adds the card to the phone's wallet.
    [HttpPost("card/phone-wallet")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> PhoneWallet([FromBody] PhoneWalletRequest body, [FromServices] SvcCards cards, CancellationToken ct) =>
        Results.Ok(await cards.PhoneWalletAsync(User.AccountId(), body, ct));

    public sealed record CardOrderBody(ContactDetailsV1? Delivery);
}
