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
    // OP items 1-5: date range (country's local days, checked), exact search by number, passport or name (audited),
    // filters, views all / mine / unclaimed and server-side sorting from an allow-list.
    [HttpGet("applications")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> QueuePage([FromQuery] ApplicationStatus? status, [FromQuery] int? page, [FromQuery] int? size,
        [FromQuery] string? view, [FromQuery] string? number, [FromQuery] string? passport, [FromQuery] string? name, [FromQuery] string? nationality,
        [FromQuery] string? risk, [FromQuery] bool? overdue, [FromQuery] bool? expedited, [FromQuery] string? from, [FromQuery] string? to,
        [FromQuery] string? sort, [FromQuery] string? dir, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var response = Response;
        var user = User;
        var (items, total) = await svc.QueuePageAsync(new QueueQuery(status, view, number, passport, name, nationality, risk, overdue == true, expedited == true, from, to, sort, dir == "desc", page ?? 1, size ?? 200), user.Subject(), ct);
        response.Headers["X-Total-Count"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Ok(items);
    }

    [HttpGet("applications/claim-next")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> CanClaimNext([FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(new { available = await svc.CanClaimNextAsync(user.Subject(), user.RoleOf(), ct) });
    }

    // OP item 3: the first unclaimed case in queue order that the caller may take; 204 when nothing waits.
    [HttpPost("applications/claim-next")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> ClaimNext([FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        return await svc.ClaimNextAsync(user.Subject(), user.RoleOf(), ct) is { } id ? Results.Ok(new { applicationId = id }) : Results.NoContent();
    }

    // OP item 7: a supervisor gives the case to a named staff member, with a reason (audited).
    [HttpPost("applications/{id:guid}/reassign")]
    [RequiredPermission(Permissions.ApplicationsSupervise)]
    public async Task<IResult> Reassign([FromRoute] Guid id, [FromBody] ReassignRequest input, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        await svc.ReassignAsync(id, input.AccountId, input.Reason, user.Subject(), ct);
        return Results.NoContent();
    }

    // OP item 7: who the supervisor may give the open task to.
    [HttpGet("applications/{id:guid}/assignees")]
    [RequiredPermission(Permissions.ApplicationsSupervise)]
    public async Task<IResult> Assignees([FromRoute] Guid id, [FromServices] SvcCaseReview svc, CancellationToken ct) =>
        Results.Ok(await svc.AssigneesAsync(id, ct));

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
    public async Task<IResult> Release([FromRoute] Guid id, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] ReleaseRequest? input, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        // OP item 7: a supervisor (by permission) may release anyone's claim, with a reason.
        var user = User;
        await svc.ReleaseAsync(id, user.Subject(), ct, user.Holds(Permissions.ApplicationsSupervise), input?.Reason);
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

    // ADR-071: the forms of Workflow > Forms an officer may attach to a request for information.
    [HttpGet("information-request-forms")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> InformationRequestForms([FromServices] Vnti.Infra.Services.Workflow.SvcCountryForms forms, CancellationToken ct) =>
        Results.Ok(await forms.ListAsync(ct));

    // The documents an officer may ask for: the lookup information-documents and the additional ones.
    [HttpGet("information-request-documents")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> InformationRequestDocuments([FromServices] SvcCaseReview svc, CancellationToken ct) =>
        Results.Ok(await svc.RequestableDocumentsAsync(ct));

    [HttpPost("applications/{id:guid}/information-requests")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> Active([FromRoute] Guid id, [FromBody] RfiRequest input, [FromServices] SvcCaseReview svc, [FromServices] Vnti.Infra.Services.Settings.SvcCountrySettings settings, CancellationToken ct)
    {
        var user = User;
        var days = input.RespondWithinDays is > 0 ? input.RespondWithinDays.Value
            : (await settings.ActiveAsync(ct)).Body.CaseHandling?.RfiDefaultDays ?? new Vnti.Infra.Services.Settings.CaseHandlingSettings().RfiDefaultDays;
        await svc.RequestInformationAsync(id, input.Question, days, input.Documents, input.FormCode, user.Subject(), ct);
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
        return Results.Ok(await svc.ResolveAsync(id, hitId, input, user.Subject(), ct, user.Holds(Permissions.ApplicationsSupervise)));
    }

    // Cross-country data requests (FR-FED-003..006).
    [HttpGet("applications/{id:guid}/cross-border-requests")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> ForApplication([FromRoute] Guid id, [FromServices] SvcCrossBorder svc, CancellationToken ct) =>
        Results.Ok(await svc.ForApplicationAsync(id, ct));

    [HttpPost("applications/{id:guid}/employer-review")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> CompleteEmployerReview([FromRoute] Guid id, [FromBody] ReasonRequest input, [FromServices] SvcAuthorisations svc, CancellationToken ct)
    {
        var user = User;
        await svc.CompleteEmployerReviewAsync(id, input.Reason, user.Subject(), ct);
        return Results.NoContent();
    }
}
