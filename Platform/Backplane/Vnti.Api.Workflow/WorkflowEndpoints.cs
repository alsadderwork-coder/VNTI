using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Vnti.Api.Common;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Node;
using Vnti.Infra.Services.Workflow;

namespace Vnti.Api.Workflow;

public sealed record WorkflowEventInput(string Event);

/// <summary>
/// Workflow routes of a National Node (ADR-007, ADR-024 amendment). They live in their own project, like AMAN's
/// workflow API, but the node host maps them: a step and the case change it causes commit in one transaction.
/// </summary>
public static class WorkflowEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>Provider callbacks that resume a waiting workflow; authenticated by HMAC signature, not by a token.</summary>
    public static void MapWorkflowCallbacks(this IEndpointRouteBuilder app)
    {
        // Destination identity provider callback (ADR-034): the outcomes of a traveller's session.
        app.MapPost("/identity/v1/sessions/result", async (HttpContext http, SvcDestinationIdentity identity, SvcWorkflowRuntime workflow, CancellationToken ct) =>
        {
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
        }).AllowAnonymous().WithUnitOfWork();
    }

    /// <summary>Officer routes under /api/countries/{country}.</summary>
    public static void MapWorkflowEndpoints(this RouteGroupBuilder country)
    {
        // An officer signals a country-defined event that a waitForEvent step is waiting for.
        country.MapPost("/applications/{id:guid}/workflow/events", async (Guid id, WorkflowEventInput input, ClaimsPrincipal user, SvcWorkflowRuntime svc, CancellationToken ct) =>
            await svc.SignalAsync(id, input.Event, user.Subject(), system: false, ct)
                ? Results.NoContent()
                : throw ServiceProblemException.Conflict("not-waiting", $"the workflow is not waiting for '{input.Event}'"))
            .RequirePermission(Permissions.ApplicationsDecide);
    }
}
