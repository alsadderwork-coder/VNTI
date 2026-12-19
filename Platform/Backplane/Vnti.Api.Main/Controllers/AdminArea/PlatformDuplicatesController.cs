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
public sealed class PlatformDuplicatesController : ControllerBase
{
    [HttpGet("duplicates")]
    [RequiredPermission(Permissions.DuplicateReview)]
    public async Task<IResult> List([FromQuery] bool? openOnly, [FromQuery] string? from, [FromQuery] string? to, [FromServices] SvcDuplicateReview svc, [FromServices] Vnti.Infra.Services.Settings.CountryDays days, CancellationToken ct)
    {
        // OP item 1: an optional date range of when the case was opened, the country's local days, checked here too.
        var range = await days.ParseAsync(from, to, ct);
        var user = User;
        var cases = await svc.ListAsync(openOnly ?? true, user.Subject(), ct);
        return Results.Ok(range is null ? cases : cases.Where(c => range.Contains(c.CreatedAt)).ToList());
    }

    [HttpPost("duplicates/{id:guid}/resolve")]
    [RequiredPermission(Permissions.DuplicateReview)]
    public async Task<IResult> Resolve([FromRoute] Guid id, [FromBody] ResolveDuplicateRequest input, [FromServices] SvcDuplicateReview svc, CancellationToken ct)
    {
        var user = User;
        await svc.ResolveAsync(id, input.Duplicate, input.Reason, user.Subject(), ct);
        return Results.NoContent();
    }
}
