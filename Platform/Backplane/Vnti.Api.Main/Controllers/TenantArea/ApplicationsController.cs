using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Node;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Trips;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class ApplicationsController : ControllerBase
{
    // Paged when page is given: the body stays a list and X-Total-Count carries the total (compatible with older clients).
    [HttpGet("applications")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> QueuePage([FromQuery] ApplicationStatus? status, [FromQuery] int? page, [FromQuery] int? size, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var response = Response;
        var (items, total) = await svc.QueuePageAsync(status, page ?? 1, size ?? 200, ct);
        response.Headers["X-Total-Count"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Ok(items);
    }

    [HttpGet("applications/{id:guid}")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> Get([FromRoute] Guid id, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.GetAsync(id, user.Subject(), ct));
    }

    // ADR-040: one document received with the application, audited; served as a download, never rendered inline.
    [HttpGet("applications/{id:guid}/attachments/{attachmentId:guid}")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> OpenAttachment([FromRoute] Guid id, [FromRoute] Guid attachmentId, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        var (fileName, mediaType, content) = await svc.OpenAttachmentAsync(id, attachmentId, user.Subject(), ct);
        return Results.File(content, mediaType, fileName);
    }

    // ADR-041: pre-travel checks of trips the traveller declared under this application.
    [HttpGet("applications/{id:guid}/trips")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> List([FromRoute] Guid id, [FromServices] SvcTripChecks svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(id, ct));

    // ADR-063: an officer clears, or asks the traveller to act on, a trip the workflow held for review (auto-clear off).
    [HttpPost("applications/{id:guid}/trips/{checkId:guid}/decision")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> DecideTrip([FromRoute] Guid id, [FromRoute] Guid checkId, [FromBody] TripDecisionRequest input, [FromServices] SvcTripChecks svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.DecideAsync(id, checkId, input.Clear, user.Subject(), ct));
    }

    [HttpPost("applications/{id:guid}/legal-hold")]
    [RequiredPermission(Permissions.AuthorisationsManage)]
    public async Task<IResult> SetLegalHold([FromRoute] Guid id, [FromBody] LegalHoldRequest input, [FromServices] SvcCaseRetention svc, CancellationToken ct)
    {
        var user = User;
        await svc.SetLegalHoldAsync(id, input.Hold, input.Reason, user.Subject(), ct);
        return Results.NoContent();
    }

    [HttpPost("applications/{id:guid}/claim")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> Claim([FromRoute] Guid id, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        await svc.ClaimAsync(id, user.Subject(), user.RoleOf(), ct);
        return Results.NoContent();
    }

    [HttpPost("applications/{id:guid}/release")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> Release([FromRoute] Guid id, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        await svc.ReleaseAsync(id, user.Subject(), ct);
        return Results.NoContent();
    }

    [HttpPost("applications/{id:guid}/decision")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> Decide([FromRoute] Guid id, [FromBody] DecisionInput input, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        await svc.DecideAsync(id, input, user.Subject(), ct);
        return Results.NoContent();
    }

    [HttpPost("applications/{id:guid}/information-requests")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> Active([FromRoute] Guid id, [FromBody] RfiRequest input, [FromServices] SvcCaseReview svc, [FromServices] Vnti.Infra.Services.Settings.SvcCountrySettings settings, CancellationToken ct)
    {
        var user = User;
        var days = input.RespondWithinDays is > 0 ? input.RespondWithinDays.Value
            : (await settings.ActiveAsync(ct)).Body.CaseHandling?.RfiDefaultDays ?? new Vnti.Infra.Services.Settings.CaseHandlingSettings().RfiDefaultDays;
        await svc.RequestInformationAsync(id, input.Question, days, user.Subject(), ct);
        return Results.NoContent();
    }

    // Refunds (FR-PAY-006): asked by a supervisor, confirmed by the provider's webhook.
    [HttpPost("applications/{id:guid}/payment/refund")]
    [RequiredPermission(Permissions.PaymentsRefund)]
    public async Task<IResult> RequestRefund([FromRoute] Guid id, [FromBody] RefundInput input, [FromServices] SvcPayments svc, CancellationToken ct)
    {
        var user = User;
        var order = await svc.RequestRefundAsync(id, input.Amount, input.Reason, user.Subject(), ct);
        return Results.Ok(new { order.Status, order.Amount, order.Currency, order.RefundedAmount, order.RefundRequestedAmount });
    }

    // Screening hits and their resolution (FR-SEC-002, 004).
    [HttpPost("applications/{id:guid}/screening-hits/{hitId:guid}/resolve")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> Resolve([FromRoute] Guid id, [FromRoute] Guid hitId, [FromBody] ScreeningResolutionInput input, [FromServices] SvcScreening svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ResolveAsync(id, hitId, input, user.Subject(), ct));
    }

    // Cross-country data requests (FR-FED-003..006).
    [HttpGet("applications/{id:guid}/cross-border-requests")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> ForApplication([FromRoute] Guid id, [FromServices] SvcCrossBorder svc, CancellationToken ct) =>
        Results.Ok(await svc.ForApplicationAsync(id, ct));

    [HttpPost("applications/{id:guid}/cross-border-requests")]
    [RequiredPermission(Permissions.CrossBorderRequest)]
    public async Task<IResult> RequestCrossBorder([FromRoute] Guid id, [FromBody] CrossBorderRequestInput input, [FromServices] SvcCrossBorder svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.RequestAsync(id, input, user.Subject(), ct));
    }

    [HttpPost("applications/{id:guid}/employer-review")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> CompleteEmployerReview([FromRoute] Guid id, [FromBody] ReasonRequest input, [FromServices] SvcAuthorisations svc, CancellationToken ct)
    {
        var user = User;
        await svc.CompleteEmployerReviewAsync(id, input.Reason, user.Subject(), ct);
        return Results.NoContent();
    }
}
