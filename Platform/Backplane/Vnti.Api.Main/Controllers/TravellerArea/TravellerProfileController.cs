using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Home;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Identity;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Travellers;

namespace Vnti.Api.Main.Controllers.TravellerArea;

[Route("api/traveller")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class TravellerProfileController : ControllerBase
{
    /// <summary>
    /// ADR-079: whether the session still holds (401 when the account is gone or switched off), and whether the traveller
    /// has sent an application. The portal and the app show their menu from this, not from what the device remembers.
    /// </summary>
    [HttpGet("session")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Session([FromServices] SvcSubmissions svc, CancellationToken ct) =>
        await svc.SessionAsync(User.AccountId(), ct) is { } session ? Results.Ok(session) : Results.Unauthorized();

    [HttpGet("profile")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> Get([FromServices] SvcProfile svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.GetAsync(user.AccountId(), ct));
    }

    // Financial evidence (FR-FIN): the document stays in the vault; destinations receive assertions only.
    [HttpPut("language")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> SetLanguage([FromBody] LanguageRequest request, [FromServices] SvcTravellerAccounts svc, CancellationToken ct)
    {
        var user = User;
        await svc.SetLanguageAsync(user.AccountId(), request.Language, ct);
        return Results.NoContent();
    }

    [HttpPut("profile/personal")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> UpdatePersonal([FromBody] PersonalInput details, [FromServices] SvcProfile svc, CancellationToken ct)
    {
        var user = User;
        await svc.UpdatePersonalAsync(user.AccountId(), details, ct);
        return Results.NoContent();
    }

    [HttpPut("profile/names")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> SetNames([FromBody] IReadOnlyList<NameInput> names, [FromServices] SvcProfile svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SetNamesAsync(user.AccountId(), names, ct));
    }

    [HttpGet("document-types")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public IResult GetDocumentTypes([FromServices] SvcProfile svc) =>
        Results.Ok(svc.DocumentTypes);

    [HttpPost("profile/documents")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> AddDocument([FromBody] DocumentInput input, [FromServices] SvcProfile svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.AddDocumentAsync(user.AccountId(), input, ct));
    }

    // Ahmad 24 December 2026: a document can be removed until the identity check has passed for it.
    [HttpDelete("profile/documents/{id:guid}")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> RemoveDocument(Guid id, [FromServices] SvcProfile svc, CancellationToken ct)
    {
        await svc.RemoveDocumentAsync(User.AccountId(), id, ct);
        return Results.NoContent();
    }

    // ADR-079: the picture of the page of a passport without a chip. Only its owner and this country's officers open it.
    [HttpPost("profile/documents/{id:guid}/page")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> AddPassportPage([FromRoute] Guid id, [FromBody] PassportPageInput input, [FromServices] SvcDocumentReview svc, CancellationToken ct)
    {
        await svc.AddPageAsync(User.AccountId(), id, input, ct);
        return Results.NoContent();
    }

    [HttpGet("profile/documents/{id:guid}/page")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> PassportPage([FromRoute] Guid id, [FromServices] SvcProfile profiles, [FromServices] SvcFacePhotos photos, CancellationToken ct)
    {
        var traveller = await profiles.GetTravellerAsync(User.AccountId(), ct);
        var (mediaType, content) = await photos.OpenAsync(traveller.Id, FacePhotos.Page(id), User.Subject(), purpose: null, ct);
        return Results.File(content, mediaType);
    }

    // ADR-083: the face on that picture, shown to the traveller before the selfie. 404 where no face service cut it out.
    [HttpGet("profile/documents/{id:guid}/portrait")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> PassportPortrait([FromRoute] Guid id, [FromServices] SvcProfile svc, CancellationToken ct) =>
        Results.File(await svc.PageFaceAsync(User.AccountId(), id, ct), "image/jpeg");

    // ADR-083: the passport step. The chip gives the passport and the personal details; the face check comes later.
    [HttpPost("profile/passport/chip")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> ReadPassport([FromBody] ChipDataInput input, [FromServices] SvcProfile svc, CancellationToken ct) =>
        Results.Ok(await svc.ReadPassportAsync(User.AccountId(), input.Data(), ct));

    [HttpGet("profile/continuity")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> ContinuityCases([FromServices] SvcProfile svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ContinuityCasesAsync(user.AccountId(), ct));
    }

    [HttpPost("profile/continuity")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> RequestContinuity([FromBody] ContinuityRequestInput input, [FromServices] SvcProfile svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.RequestContinuityAsync(user.AccountId(), input, ct));
    }

    [HttpPost("profile/continuity/withdraw")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> WithdrawContinuity([FromServices] SvcProfile svc, CancellationToken ct)
    {
        var user = User;
        await svc.WithdrawContinuityAsync(user.AccountId(), ct);
        return Results.NoContent();
    }

    // ADR-063 (walkthrough item 7): the home service's Active/Chip Authentication challenge for the chip being read.
    [HttpPost("profile/chip/challenge")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public IResult ChipChallenge([FromBody] ChipChallengeRequest input, [FromServices] Vnti.Infra.Security.Chip.ChipAuthenticityTerminal terminal) =>
        Results.Ok(terminal.Challenge(User.AccountId(), input.Dg14, input.Dg15));

    // ADR-075: opens one live face capture with the country's real provider for the traveller app.
    [HttpPost("profile/identity-capture")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public IResult StartIdentityCapture([FromServices] Vnti.Infra.Security.IdentityCaptureTerminal terminal) =>
        Results.Ok(terminal.Start(User.AccountId()));

    [HttpPost("profile/verify-identity")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> VerifyIdentity([FromBody] VerifyIdentityRequest input, [FromServices] SvcProfile svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.VerifyIdentityAsync(user.AccountId(), input.FaceToken, ct, input.AdditionalCaptures(), input.ChipData(), input.Mrz));
    }

    [HttpGet("profile/employer")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> GetTraveller([FromServices] SvcProfile profiles, [FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(new EmployerRequest(svc.GetEmployer(await profiles.GetTravellerAsync(user.AccountId(), ct))));
    }

    // ADR-051 decision 6: address and phone, sent only where a service asks for them.
    [HttpPut("profile/contact")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> UpdateContact([FromBody] ContactRequest input, [FromServices] SvcProfile profiles, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(new ContactRequest(await profiles.SetContactAsync(user.AccountId(), input.Contact, ct)));
    }

    [HttpPut("profile/employer")]
    [RequiredPermission(Permissions.ProfileSelf)]
    public async Task<IResult> UpdateEmployer([FromBody] EmployerRequest input, [FromServices] SvcSubmissions svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(new { informed = await svc.UpdateEmployerAsync(user.AccountId(), input.Employer, ct) });
    }
}
