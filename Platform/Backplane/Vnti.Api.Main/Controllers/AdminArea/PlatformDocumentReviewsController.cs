using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Travellers;

namespace Vnti.Api.Main.Controllers.AdminArea;

/// <summary>ADR-079: passports without a chip, checked by this country's identity reviewers.</summary>
[Route("api/platform")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class PlatformDocumentReviewsController : ControllerBase
{
    [HttpGet("document-reviews")]
    [RequiredPermission(Permissions.DuplicateReview)]
    public async Task<IResult> List([FromQuery] bool? openOnly, [FromQuery] string? from, [FromQuery] string? to, [FromServices] SvcDocumentReview svc, [FromServices] Vnti.Infra.Services.Settings.CountryDays days, CancellationToken ct)
    {
        var range = await days.ParseAsync(from, to, ct);
        var cases = await svc.ListAsync(openOnly ?? true, User.Subject(), ct);
        return Results.Ok(range is null ? cases : cases.Where(c => range.Contains(c.CreatedAt)).ToList());
    }

    [HttpPost("document-reviews/{id:guid}/decide")]
    [RequiredPermission(Permissions.DuplicateReview)]
    public async Task<IResult> Decide([FromRoute] Guid id, [FromBody] DocumentReviewDecision input, [FromServices] SvcDocumentReview svc, CancellationToken ct)
    {
        await svc.DecideAsync(id, input, User.Subject(), ct);
        return Results.NoContent();
    }

    [HttpGet("documents/{documentId:guid}/page")]
    [RequiredPermission(Permissions.DuplicateReview)]
    public async Task<IResult> Page([FromRoute] Guid documentId, [FromServices] SvcDocumentReview svc, CancellationToken ct)
    {
        var (mediaType, content) = await svc.OpenPageAsync(documentId, User.Subject(), ct);
        return Results.File(content, mediaType);
    }
}
