using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Workflow;

namespace Vnti.Api.Workflow.Controllers;

[ApiController]
[VntiDeployment(VntiHost.Integration, StoreKind.Node)]
public sealed class WorkflowCallbacksController : ControllerBase
{
    // Destination identity provider callback (ADR-034): the outcomes of a traveller's session.
    [HttpPost("/identity/v1/sessions/result")]
    [AllowAnonymous]
    [UnitOfWork]
    public async Task<IResult> ReceiveIdentityResult([FromServices] SvcDestinationIdentity identity, [FromServices] SvcWorkflowRuntime workflow, CancellationToken ct)
    {
        var http = HttpContext;
        using var reader = new StreamReader(http.Request.Body);
        var body = await reader.ReadToEndAsync(ct);
        if (!identity.VerifySignature(http.Request.Headers[SvcDestinationIdentity.SignatureHeader], body))
        {
            await AccessDenial.AuditAsync(http, "identity.callback-rejected", "signature missing, wrong or outside tolerance");
            return Results.Unauthorized();
        }

        var input = JsonSerializer.Deserialize<IdentitySessionResult>(body, Json);
        if (input is null || string.IsNullOrWhiteSpace(input.Reference) || string.IsNullOrWhiteSpace(input.SessionId))
        {
            return Results.BadRequest();
        }

        if (await identity.ApplyResultAsync(input with { Checks = input.Checks ?? [] }, ct) is not { } applicationId)
        {
            return Results.NotFound();
        }

        await workflow.SignalAsync(applicationId, SystemEvents.IdentityVerified, SvcDestinationIdentity.Actor, system: true, ct);
        return Results.Ok();
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
}
