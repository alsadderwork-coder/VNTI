using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Main.Models.Home;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Travellers;

namespace Vnti.Api.Main.Controllers.AdminArea;

[Route("api/platform")]
[ApiController]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Home)]
public sealed class PlatformContinuityController : ControllerBase
{
    // Identity continuity (FR-ID-011) is decided by the same reviewers as duplicates: both are identity reviews.
    [HttpGet("continuity")]
    [RequiredPermission(Permissions.DuplicateReview)]
    public async Task<IResult> ContinuityReview([FromQuery] bool? openOnly, [FromServices] SvcProfile svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ContinuityReviewAsync(openOnly ?? true, user.Subject(), ct));
    }

    [HttpPost("continuity/{id:guid}/decide")]
    [RequiredPermission(Permissions.DuplicateReview)]
    public async Task<IResult> DecideContinuity([FromRoute] Guid id, [FromBody] DecideDataRequest input, [FromServices] SvcProfile svc, CancellationToken ct)
    {
        var user = User;
        await svc.DecideContinuityAsync(id, input.Approve, input.Note, user.Subject(), ct);
        return Results.NoContent();
    }
}
