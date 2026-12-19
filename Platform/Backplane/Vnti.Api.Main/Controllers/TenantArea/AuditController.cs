using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Audit;
using Vnti.Core.Services.Security;

namespace Vnti.Api.Main.Controllers.TenantArea;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class AuditController : ControllerBase
{
    [HttpGet("audit/head")]
    [RequiredPermission(Permissions.AuditRead)]
    public async Task<IResult> GetHead([FromServices] ISvcAudit audit, CancellationToken ct) =>
        Results.Ok(await audit.GetHeadAsync(ct));

    // OP items 1, 8: the trail itself, newest first, for a date range in the country's local days (default and checks as
    // every list), optionally one action; actors shown by name. Reading the trail is itself audited.
    [HttpGet("audit/entries")]
    [RequiredPermission(Permissions.AuditRead)]
    public async Task<IResult> Entries([FromQuery] string? from, [FromQuery] string? to, [FromQuery] string? action, [FromQuery] int? page, [FromQuery] int? size,
        [FromServices] Vnti.Infra.NHibernate.UnitOfWork unitOfWork, [FromServices] Vnti.Infra.Services.Settings.CountryDays days,
        [FromServices] Vnti.Infra.Services.Identity.SvcStaffDirectory staff, [FromServices] Vnti.Infra.Services.Audit.SvcAudit audit, CancellationToken ct)
    {
        var range = await days.ParseAsync(from, to, ct);
        var take = Math.Clamp(size ?? 50, 1, 200);
        var skip = (Math.Max(1, page ?? 1) - 1) * take;
        var query = unitOfWork.Session.Query<Vnti.Core.Domain.Entities.AuditEvent>();
        if (range is not null)
        {
            query = query.Where(e => e.OccurredAt >= range.From && e.OccurredAt < range.To);
        }

        if (!string.IsNullOrWhiteSpace(action))
        {
            query = query.Where(e => e.Action == action);
        }

        var total = await NHibernate.Linq.LinqExtensionMethods.CountAsync(query, ct);
        var rows = await NHibernate.Linq.LinqExtensionMethods.ToListAsync(query.OrderByDescending(e => e.Sequence).Skip(skip).Take(take), ct);
        var names = await staff.NamesAsync(rows.Select(r => r.ActorId), ct);
        var user = User;
        await audit.AppendAsync(unitOfWork.Session, new Vnti.Core.Domain.Common.AuditEntry(user.Subject(), "audit.read", Vnti.Core.Domain.Constants.AuditOutcomes.Succeeded, Reason: $"{range?.From:O}..{range?.To:O} {action}".Trim()), ct);
        var response = Response;
        response.Headers["X-Total-Count"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Results.Ok(rows.Select(r => new { r.Sequence, r.OccurredAt, actor = names[r.ActorId], r.ActorRole, r.Action, r.TargetType, r.TargetId, r.Outcome, r.Reason, r.Purpose }));
    }

    [HttpGet("audit/verify")]
    [RequiredPermission(Permissions.AuditRead)]
    public async Task<IResult> Verify([FromServices] ISvcAudit audit, CancellationToken ct) =>
        Results.Ok(await audit.VerifyAsync(ct));
}
