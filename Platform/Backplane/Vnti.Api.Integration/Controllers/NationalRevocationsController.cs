using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.Services.Authorisations;
using static Vnti.Api.Integration.Controllers.FeedReader;

namespace Vnti.Api.Integration.Controllers;

[ApiController]
[VntiDeployment(VntiHost.Integration, StoreKind.Node)]
public sealed class NationalRevocationsController : ControllerBase
{
    // National ETA or eVisa system callback (ADR-033 R2): a national revocation, authenticated by HMAC signature.
    [HttpPost("/national/v1/revocations")]
    [AllowAnonymous]
    [UnitOfWork]
    public async Task<IResult> ReceiveRevocations([FromServices] SvcNationalAuthorisation national, [FromServices] SvcAuthorisations authorisations, CancellationToken ct)
    {
        var http = HttpContext;
        using var reader = new StreamReader(http.Request.Body);
        var body = await reader.ReadToEndAsync(ct);
        if (!national.VerifySignature(http.Request.Headers[SvcNationalAuthorisation.SignatureHeader], body))
        {
            await AccessDenial.AuditAsync(http, "national.callback-rejected", "signature missing, wrong or outside tolerance");
            return Results.Unauthorized();
        }

        var input = JsonSerializer.Deserialize<NationalRevocationInput>(body, FeedJson);
        if (input is null || string.IsNullOrWhiteSpace(input.Reference))
        {
            return Results.BadRequest();
        }

        return await authorisations.NationalRevocationAsync(national, input, ct) ? Results.Ok() : Results.NotFound();
    }
}
