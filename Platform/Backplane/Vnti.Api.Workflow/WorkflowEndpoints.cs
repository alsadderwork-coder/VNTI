using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Vnti.Api.Common;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Services.Workflow;
using Vnti.Infra.Settings;

namespace Vnti.Api.Workflow;

public sealed record WorkflowEventInput(string Event);

public sealed record WorkflowValidateInput(JsonElement Definition);

public sealed record BlockSubmitInput(string ChangeNote);

public sealed record BlockReturnInput(string Reason);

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

        // ADR-038: designer support. The catalogue lists step types, activities and the facts a condition may test.
        country.MapGet("/workflow/catalogue", async (Guid? productId, SvcProducts products, CancellationToken ct) =>
        {
            if (productId is not { } id)
            {
                return Results.Ok(WorkflowCatalogue.View());
            }

            var version = (await products.ListAsync(ct)).FirstOrDefault(v => v.Id == id) ?? throw ServiceProblemException.NotFound("product version");
            var definition = ProductDefinition.Parse(version.DesignJson ?? version.DefinitionJson);
            return Results.Ok(WorkflowCatalogue.View(definition.Workflow, definition.Questions));
        }).RequirePermission(Permissions.ProductsManage);
        country.MapPost("/workflow/validate", async (WorkflowValidateInput input, SvcProducts products, CancellationToken ct) =>
            Results.Ok(await products.ValidateAsync(input.Definition.GetRawText(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        // Named connections an HTTP step may call: names, hosts and whether a secret is configured, never the secret.
        country.MapGet("/workflow/connections", (SvcWorkflowHttp http) => Results.Ok(http.Connections()))
            .RequirePermission(Permissions.ProductsManage);

        // Reusable blocks (ADR-038 D2): versioned, dual control, snapshotted into a product version on submission.
        country.MapGet("/workflow/blocks", async (SvcWorkflowBlocks svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapGet("/workflow/blocks/{id:guid}", async (Guid id, SvcWorkflowBlocks svc, CancellationToken ct) => Results.Ok(await svc.GetAsync(id, ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/workflow/blocks", async (WorkflowBlockInput input, ClaimsPrincipal user, SvcWorkflowBlocks svc, CancellationToken ct) =>
            Results.Ok(await svc.CreateDraftAsync(input, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPut("/workflow/blocks/{id:guid}", async (Guid id, WorkflowBlockInput input, ClaimsPrincipal user, SvcWorkflowBlocks svc, CancellationToken ct) =>
            Results.Ok(await svc.UpdateDraftAsync(id, input, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/workflow/blocks/{id:guid}/submit", async (Guid id, BlockSubmitInput input, ClaimsPrincipal user, SvcWorkflowBlocks svc, CancellationToken ct) =>
            Results.Ok(await svc.SubmitAsync(id, input.ChangeNote, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/workflow/blocks/{id:guid}/approve", async (Guid id, ClaimsPrincipal user, SvcWorkflowBlocks svc, CancellationToken ct) =>
            Results.Ok(await svc.ApproveAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/workflow/blocks/{id:guid}/return", async (Guid id, BlockReturnInput input, ClaimsPrincipal user, SvcWorkflowBlocks svc, CancellationToken ct) =>
            Results.Ok(await svc.ReturnAsync(id, input.Reason, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);

        // Runs (ADR-038 C10): paged list without personal data, and one run with its history and saved facts.
        country.MapGet("/workflow/runs", async (string? product, WorkflowStatus? status, string? step, DateTimeOffset? from, DateTimeOffset? to, int? page, int? size, SvcWorkflowRuns svc, CancellationToken ct) =>
            Results.Ok(await svc.SearchAsync(new RunFilter(product, status, step, from, to, page, size), ct)))
            .RequirePermission(Permissions.ApplicationsRead);
        country.MapGet("/workflow/runs/{id:guid}", async (Guid id, SvcWorkflowRuns svc, CancellationToken ct) => Results.Ok(await svc.GetAsync(id, ct)))
            .RequirePermission(Permissions.ApplicationsRead);
        country.MapGet("/applications/{id:guid}/workflow/run", async (Guid id, SvcWorkflowRuns svc, CancellationToken ct) =>
            await svc.ForApplicationAsync(id, ct) is { } run ? Results.Ok(await svc.GetAsync(run, ct)) : Results.NotFound())
            .RequirePermission(Permissions.ApplicationsRead);

        // ADR-045 (AMAN parity): the library of products and blocks, packages, and control of a running case.
        country.MapGet("/workflow/library/{kind}", async (string kind, bool? includeArchived, string? classification, SvcWorkflowLibrary svc, CancellationToken ct) =>
            Results.Ok(await svc.ListAsync(kind, includeArchived ?? false, classification, ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapGet("/workflow/library/{kind}/{code}/versions", async (string kind, string code, SvcWorkflowLibrary svc, CancellationToken ct) =>
            Results.Ok(await svc.VersionsAsync(kind, code, ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapGet("/workflow/classifications", async (SvcWorkflowLibrary svc, CancellationToken ct) => Results.Ok(await svc.ClassificationsAsync(ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPut("/workflow/library/{kind}/{code}/classifications", async (string kind, string code, ClassificationsInput input, ClaimsPrincipal user, SvcWorkflowLibrary svc, CancellationToken ct) =>
            Results.Ok(await svc.SetClassificationsAsync(kind, code, input.Classifications, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/workflow/library/{kind}/{code}/archive", async (string kind, string code, ClaimsPrincipal user, SvcWorkflowLibrary svc, CancellationToken ct) =>
            Results.Ok(await svc.SetArchivedAsync(kind, code, archived: true, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/workflow/library/{kind}/{code}/restore", async (string kind, string code, ClaimsPrincipal user, SvcWorkflowLibrary svc, CancellationToken ct) =>
            Results.Ok(await svc.SetArchivedAsync(kind, code, archived: false, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/products/by-code/{code}/activate", async (string code, ClaimsPrincipal user, SvcWorkflowLibrary svc, CancellationToken ct) =>
            Results.Ok(await svc.SetActiveAsync(code, active: true, reason: null, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/products/by-code/{code}/deactivate", async (string code, ReasonedInput input, ClaimsPrincipal user, SvcWorkflowLibrary svc, CancellationToken ct) =>
            Results.Ok(await svc.SetActiveAsync(code, active: false, input.Reason, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/products/{id:guid}/new-version", async (Guid id, ClaimsPrincipal user, SvcWorkflowLibrary svc, CancellationToken ct) =>
            Results.Ok(await svc.NewProductVersionAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/products/{id:guid}/clone", async (Guid id, CloneInput input, ClaimsPrincipal user, SvcWorkflowLibrary svc, CancellationToken ct) =>
            Results.Ok(await svc.CloneProductAsync(id, input, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/workflow/packages/export", async (PackageExportInput input, ClaimsPrincipal user, SvcWorkflowPackages svc, CancellationToken ct) =>
            Results.Ok(await svc.ExportAsync(input, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/workflow/packages/preview", async (WorkflowPackage package, SvcWorkflowPackages svc, CancellationToken ct) =>
            Results.Ok(await svc.PreviewAsync(package, ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/workflow/packages/import", async (PackageImportInput input, ClaimsPrincipal user, SvcWorkflowPackages svc, CancellationToken ct) =>
            Results.Ok(await svc.ImportAsync(input, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapGet("/applications/{id:guid}/workflow/actions", async (Guid id, SvcWorkflowRuntime svc, CancellationToken ct) =>
            Results.Ok(await svc.ActionsAsync(id, ct)))
            .RequirePermission(Permissions.ApplicationsRead);
        country.MapPost("/applications/{id:guid}/workflow/return", async (Guid id, ReturnToStepInput input, ClaimsPrincipal user, SvcWorkflowRuntime svc, CancellationToken ct) =>
        {
            await svc.ReturnToStepAsync(id, input, user.Subject(), ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.WorkflowControl);
        country.MapPost("/applications/{id:guid}/workflow/terminate", async (Guid id, ReasonedInput input, ClaimsPrincipal user, SvcWorkflowRuntime svc, CancellationToken ct) =>
        {
            await svc.TerminateAsync(id, input.Reason, user.Subject(), ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.WorkflowControl);

        // Dry run (ADR-038 C8): a synthetic case through a version's workflow in memory; nothing is stored or sent.
        country.MapGet("/products/{id:guid}/dry-run/cases", async (Guid id, SvcProducts svc, CancellationToken ct) => Results.Ok(await svc.DryRunCasesAsync(id, ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/products/{id:guid}/dry-run", async (Guid id, DryRunScript script, ClaimsPrincipal user, SvcProducts svc, CancellationToken ct) =>
            Results.Ok(await svc.DryRunAsync(id, script, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
    }
}
