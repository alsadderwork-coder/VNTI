using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Node;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Storage;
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
[CaseScoped]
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
        [FromQuery] string? sort, [FromQuery] string? dir, [FromQuery] string? kind, [FromQuery] string? shown, [FromQuery] string? type, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var response = Response;
        var user = User;
        var (items, total) = await svc.QueuePageAsync(new QueueQuery(status, view, number, passport, name, nationality, risk, overdue == true, expedited == true, from, to, sort, dir == "desc", page ?? 1, size ?? 200, kind, shown, type), user.Subject(), ct);
        response.Headers["X-Total-Count"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Ok(items);
    }

    // ADR-098: the numbers in the officer menu, for this person.
    [HttpGet("applications/waiting")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> Waiting([FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.WaitingAsync(user.Subject(), user.RoleOf(), ct));
    }

    [HttpGet("applications/claim-next")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> CanClaimNext([FromQuery] string? kind, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(new { available = await svc.CanClaimNextAsync(user.Subject(), user.RoleOf(), ct, kind) });
    }

    // OP item 3: the first unclaimed case in queue order that the caller may take; 204 when nothing waits.
    [HttpPost("applications/claim-next")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> ClaimNext([FromQuery] string? kind, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        return await svc.ClaimNextAsync(user.Subject(), user.RoleOf(), ct, kind) is { } id ? Results.Ok(new { applicationId = id }) : Results.NoContent();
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
        return Results.Ok(await svc.GetAsync(id, user.Subject(), user.RoleOf(), ct));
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

    // ADR-098: the small picture of a document on the case page; 404 when none can be made of it.
    [HttpGet("applications/{id:guid}/attachments/{attachmentId:guid}/picture")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> AttachmentPicture([FromRoute] Guid id, [FromRoute] Guid attachmentId, [FromServices] SvcCaseReview svc, CancellationToken ct) =>
        await svc.AttachmentPictureAsync(id, attachmentId, ct) is { } picture ? Results.File(picture, FilePictures.MediaType) : Results.NotFound();

    // ADR-041: pre-travel checks of trips the traveller declared under this application.
    [HttpGet("applications/{id:guid}/trips")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> List([FromRoute] Guid id, [FromServices] SvcTripChecks svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(id, ct));

    // ADR-090: bookings, airline events and border crossings this country's feeds recorded on the case, one journey per trip.
    [HttpGet("applications/{id:guid}/travel")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> Travel([FromRoute] Guid id, [FromServices] Infra.Services.Movement.SvcCaseTravel svc, CancellationToken ct) =>
        Results.Ok(await svc.ForCaseAsync(id, ct));

    // ADR-063: an officer clears, or asks the traveller to act on, a trip the workflow held for review (auto-clear off).
    [HttpPost("applications/{id:guid}/trips/{checkId:guid}/decision")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> DecideTrip([FromRoute] Guid id, [FromRoute] Guid checkId, [FromBody] TripDecisionInput input, [FromServices] SvcTripChecks svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.DecideAsync(id, checkId, input, user.Subject(), ct));
    }

    [HttpPost("applications/{id:guid}/legal-hold")]
    [RequiredPermission(Permissions.AuthorisationsManage)]
    public async Task<IResult> SetLegalHold([FromRoute] Guid id, [FromBody] LegalHoldRequest input, [FromServices] SvcCaseRetention svc, CancellationToken ct)
    {
        var user = User;
        await svc.SetLegalHoldAsync(id, input.Hold, input.Reason, user.Subject(), ct);
        return Results.NoContent();
    }

    // ADR-092: the page of a case was opened. A POST of its own, so no link, preview or reload claims anything.
    [HttpPost("applications/{id:guid}/open")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> Open([FromRoute] Guid id, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.OpenAsync(id, user.Subject(), user.RoleOf(), ct));
    }

    // ADR-097: the page was left. The case is free again when nothing was done on it.
    [HttpPost("applications/{id:guid}/leave")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> Leave([FromRoute] Guid id, [FromBody] CaseLeaveRequest input, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        await svc.LeaveAsync(id, input.ActiveAt, user.Subject(), ct);
        return Results.NoContent();
    }

    // ADR-092: the page says that the person still works on the case, at most once a minute.
    [HttpPost("applications/{id:guid}/activity")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> Activity([FromRoute] Guid id, [FromBody] CaseActivityRequest input, [FromServices] SvcCaseReview svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ActivityAsync(id, input.Edited, user.Subject(), user.RoleOf(), ct));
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

    [HttpPost("applications/{id:guid}/employer-review")]
    [RequiredPermission(Permissions.ApplicationsDecide)]
    public async Task<IResult> CompleteEmployerReview([FromRoute] Guid id, [FromBody] ReasonRequest input, [FromServices] SvcAuthorisations svc, CancellationToken ct)
    {
        var user = User;
        await svc.CompleteEmployerReviewAsync(id, input.Reason, user.Subject(), ct);
        return Results.NoContent();
    }
}
