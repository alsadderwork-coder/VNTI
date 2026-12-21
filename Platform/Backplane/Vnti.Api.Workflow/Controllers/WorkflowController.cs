using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Vnti.Api.Common;
using Vnti.Api.Common.Filters;
using Vnti.Api.Common.Mvc;
using Vnti.Api.Workflow.Models;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Workflow;

namespace Vnti.Api.Workflow.Controllers;

[Route("api/countries/{countryCode}")]
[ApiController]
[CountryScoped]
[UnitOfWork]
[VntiDeployment(VntiHost.Main, StoreKind.Node)]
public sealed class WorkflowController : ControllerBase
{
    // ADR-038: designer support. The catalogue lists step types, activities and the facts a condition may test.
    [HttpGet("workflow/catalogue")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> List([FromQuery] Guid? productId, [FromServices] SvcProducts products, [FromServices] SvcActivityCatalogue activities, [FromServices] SvcRiskMatrices riskMatrices, CancellationToken ct)
    {
        // OP item 28: the designer palette also offers the country's published catalogue activities; ADR-069 its published risk matrices.
        var country = (await activities.ListAsync(ct)).Published;
        var matrices = (await riskMatrices.ListAsync(ct)).Published;
        if (productId is not { } id)
        {
            return Results.Ok(WorkflowCatalogue.View() with { CountryActivities = country, RiskMatrices = matrices });
        }

        var version = (await products.ListAsync(ct)).FirstOrDefault(v => v.Id == id) ?? throw ServiceProblemException.NotFound("product version");
        var definition = ProductDefinition.Parse(version.DesignJson ?? version.DefinitionJson);
        var categories = country.ToDictionary(a => a.Code, a => a.Category, StringComparer.Ordinal);
        return Results.Ok(WorkflowCatalogue.View(definition.Workflow, definition.Questions, code => categories.GetValueOrDefault(code)) with { CountryActivities = country, RiskMatrices = matrices });
    }

    [HttpPost("workflow/validate")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> Validate([FromBody] WorkflowValidateInput input, [FromServices] SvcProducts products, CancellationToken ct) =>
        Results.Ok(await products.ValidateAsync(input.Definition.GetRawText(), ct));

    // Named connections an HTTP step may call: names, hosts and whether a secret is configured, never the secret.
    [HttpGet("workflow/connections")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> GetWorkflowConnections([FromServices] SvcWorkflowHttp http, CancellationToken ct) =>
        Results.Ok(await http.ConnectionsAsync(ct));

    // OP item 26: connections managed in the portal, dual control; deployment connections listed read-only.
    [HttpGet("workflow/connections/manage")]
    [RequiredPermission(Permissions.ConnectionsManage)]
    public async Task<IResult> ListManagedConnections([FromServices] SvcWorkflowConnections svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    [HttpPut("workflow/connections/{name}")]
    [RequiredPermission(Permissions.ConnectionsManage)]
    public async Task<IResult> ProposeConnection([FromRoute] string name, [FromBody] WorkflowConnectionInput input, [FromServices] SvcWorkflowConnections svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ProposeAsync(name, input, user.Subject(), ct));
    }

    [HttpPost("workflow/connections/{name}/removal")]
    [RequiredPermission(Permissions.ConnectionsManage)]
    public async Task<IResult> ProposeConnectionRemoval([FromRoute] string name, [FromBody] WorkflowConnectionRemovalInput input, [FromServices] SvcWorkflowConnections svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ProposeRemovalAsync(name, input.Reason, user.Subject(), ct));
    }

    [HttpPost("workflow/connection-changes/{id:guid}/decision")]
    [RequiredPermission(Permissions.ConnectionsManage)]
    public async Task<IResult> DecideConnectionChange([FromRoute] Guid id, [FromBody] WorkflowConnectionDecisionInput input, [FromServices] SvcWorkflowConnections svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.DecideAsync(id, input.Approve, input.Note, user.Subject(), ct));
    }

    // OP item 28: the activity catalogue (built-in operational entries plus the country's own), versioned with dual control.
    [HttpGet("workflow/activities")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ListActivities([FromServices] SvcActivityCatalogue svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    [HttpGet("workflow/activities/{id:guid}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> GetActivity([FromRoute] Guid id, [FromServices] SvcActivityCatalogue svc, CancellationToken ct) =>
        Results.Ok(await svc.GetAsync(id, ct));

    [HttpPost("workflow/activities")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> CreateActivity([FromBody] ActivityDefinitionInput input, [FromServices] SvcActivityCatalogue svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.CreateDraftAsync(input, user.Subject(), ct));
    }

    [HttpPut("workflow/activities/{id:guid}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> UpdateActivity([FromRoute] Guid id, [FromBody] ActivityDefinitionBody body, [FromServices] SvcActivityCatalogue svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.UpdateDraftAsync(id, body, user.Subject(), ct));
    }

    [HttpPost("workflow/activities/{id:guid}/submit")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> SubmitActivity([FromRoute] Guid id, [FromBody] ActivityNoteInput input, [FromServices] SvcActivityCatalogue svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SubmitAsync(id, input.Note, user.Subject(), ct));
    }

    [HttpPost("workflow/activities/{id:guid}/approve")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ApproveActivity([FromRoute] Guid id, [FromServices] SvcActivityCatalogue svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ApproveAsync(id, user.Subject(), ct));
    }

    [HttpPost("workflow/activities/{id:guid}/return")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ReturnActivity([FromRoute] Guid id, [FromBody] ActivityNoteInput input, [FromServices] SvcActivityCatalogue svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ReturnAsync(id, input.Note, user.Subject(), ct));
    }

    [HttpDelete("workflow/activities/{id:guid}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> DeleteActivityDraft([FromRoute] Guid id, [FromServices] SvcActivityCatalogue svc, CancellationToken ct)
    {
        var user = User;
        await svc.DeleteDraftAsync(id, user.Subject(), ct);
        return Results.NoContent();
    }

    // ADR-069: the library of named risk matrices, versioned with dual control.
    [HttpGet("workflow/risk-matrices")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ListRiskMatrices([FromServices] SvcRiskMatrices svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    // The builder's live test for library matrices (country settings keep their own, under settings.manage).
    [HttpPost("workflow/risk-matrices/test")]
    [RequiredPermission(Permissions.ProductsManage)]
    public IResult TestRiskMatrix([FromBody] Vnti.Api.Common.Controllers.RiskTestInput input)
    {
        var matrix = input.Matrix ?? Core.Services.Assessments.RiskMatrixSettings.Empty;
        var problems = Core.Services.Assessments.RiskEvaluator.Validate(matrix);
        return problems.Count > 0
            ? Results.Ok(new Vnti.Api.Common.Controllers.RiskTestResult(problems, null))
            : Results.Ok(new Vnti.Api.Common.Controllers.RiskTestResult([], Core.Services.Assessments.RiskEvaluator.Evaluate(matrix, input.Facts ?? new Dictionary<string, string?>())));
    }

    [HttpGet("workflow/risk-matrices/{id:guid}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> GetRiskMatrix([FromRoute] Guid id, [FromServices] SvcRiskMatrices svc, CancellationToken ct) =>
        Results.Ok(await svc.GetAsync(id, ct));

    [HttpPost("workflow/risk-matrices")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> CreateRiskMatrix([FromBody] RiskMatrixInput input, [FromServices] SvcRiskMatrices svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.CreateDraftAsync(input, user.Subject(), ct));
    }

    [HttpPut("workflow/risk-matrices/{id:guid}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> UpdateRiskMatrix([FromRoute] Guid id, [FromBody] Core.Services.Assessments.RiskMatrixBody body, [FromServices] SvcRiskMatrices svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.UpdateDraftAsync(id, body, user.Subject(), ct));
    }

    [HttpPost("workflow/risk-matrices/{id:guid}/submit")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> SubmitRiskMatrix([FromRoute] Guid id, [FromBody] ActivityNoteInput input, [FromServices] SvcRiskMatrices svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SubmitAsync(id, input.Note, user.Subject(), ct));
    }

    [HttpPost("workflow/risk-matrices/{id:guid}/approve")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ApproveRiskMatrix([FromRoute] Guid id, [FromServices] SvcRiskMatrices svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ApproveAsync(id, user.Subject(), ct));
    }

    [HttpPost("workflow/risk-matrices/{id:guid}/return")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ReturnRiskMatrix([FromRoute] Guid id, [FromBody] ActivityNoteInput input, [FromServices] SvcRiskMatrices svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ReturnAsync(id, input.Note, user.Subject(), ct));
    }

    [HttpDelete("workflow/risk-matrices/{id:guid}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> DeleteRiskMatrixDraft([FromRoute] Guid id, [FromServices] SvcRiskMatrices svc, CancellationToken ct)
    {
        var user = User;
        await svc.DeleteDraftAsync(id, user.Subject(), ct);
        return Results.NoContent();
    }

    // Reusable blocks (ADR-038 D2): versioned, dual control, snapshotted into a product version on submission.
    [HttpGet("workflow/blocks")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ListBlocks([FromServices] SvcWorkflowBlocks svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    [HttpGet("workflow/blocks/{id:guid}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> Get([FromRoute] Guid id, [FromServices] SvcWorkflowBlocks svc, CancellationToken ct) =>
        Results.Ok(await svc.GetAsync(id, ct));

    [HttpPost("workflow/blocks")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> CreateDraft([FromBody] WorkflowBlockInput input, [FromServices] SvcWorkflowBlocks svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.CreateDraftAsync(input, user.Subject(), ct));
    }

    [HttpPut("workflow/blocks/{id:guid}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> UpdateDraft([FromRoute] Guid id, [FromBody] WorkflowBlockInput input, [FromServices] SvcWorkflowBlocks svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.UpdateDraftAsync(id, input, user.Subject(), ct));
    }

    [HttpPost("workflow/blocks/{id:guid}/submit")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> Submit([FromRoute] Guid id, [FromBody] BlockSubmitInput input, [FromServices] SvcWorkflowBlocks svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SubmitAsync(id, input.ChangeNote, user.Subject(), ct));
    }

    [HttpPost("workflow/blocks/{id:guid}/approve")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> Approve([FromRoute] Guid id, [FromServices] SvcWorkflowBlocks svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ApproveAsync(id, user.Subject(), ct));
    }

    [HttpPost("workflow/blocks/{id:guid}/return")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> Return([FromRoute] Guid id, [FromBody] BlockReturnInput input, [FromServices] SvcWorkflowBlocks svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ReturnAsync(id, input.Reason, user.Subject(), ct));
    }

    [HttpDelete("workflow/blocks/{id:guid}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> DeleteBlockDraft([FromRoute] Guid id, [FromServices] SvcWorkflowBlocks svc, CancellationToken ct)
    {
        var user = User;
        await svc.DeleteDraftAsync(id, user.Subject(), ct);
        return Results.NoContent();
    }

    // ADR-059: the forms library (as AMAN's Forms). A service names forms per nationality; submission copies them in.
    [HttpGet("forms")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ListForms([FromServices] SvcCountryForms svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    [HttpGet("forms/{code}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> GetForm([FromRoute] string code, [FromServices] SvcCountryForms svc, CancellationToken ct) =>
        Results.Ok(await svc.GetAsync(code, ct));

    [HttpPut("forms/{code}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> SaveForm([FromRoute] string code, [FromBody] CountryFormInput input, [FromServices] SvcCountryForms svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SaveAsync(code, input, user.Subject(), ct));
    }

    [HttpPost("forms/{code}/delete")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> DeleteForm([FromRoute] string code, [FromServices] SvcCountryForms svc, CancellationToken ct)
    {
        var user = User;
        await svc.DeleteAsync(code, user.Subject(), ct);
        return Results.NoContent();
    }

    // ADR-072: the lookup library (as AMAN's System > Lookups). Forms and service questions name a lookup by code;
    // submitting a service version copies the active items in. Items are retired, never deleted.
    [HttpGet("lookups")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ListLookups([FromServices] SvcCountryLookups svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    [HttpGet("lookups/active")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ActiveLookups([FromServices] SvcCountryLookups svc, CancellationToken ct) =>
        Results.Ok(await svc.ActiveAsync(ct));

    [HttpGet("lookups/export")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ExportLookups([FromQuery] string? codes, [FromServices] SvcCountryLookups svc, CancellationToken ct) =>
        Results.Ok(await svc.ExportAsync((codes ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), ct));

    [HttpPost("lookups/import")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ImportLookups([FromBody] LookupImportInput input, [FromServices] SvcCountryLookups svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ImportAsync(input, user.Subject(), ct));
    }

    [HttpPost("lookups")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> CreateLookup([FromBody] CountryLookupInput input, [FromServices] SvcCountryLookups svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.CreateAsync(input, user.Subject(), ct));
    }

    [HttpGet("lookups/{code}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> GetLookup([FromRoute] string code, [FromServices] SvcCountryLookups svc, CancellationToken ct) =>
        Results.Ok(await svc.GetAsync(code, ct));

    [HttpPut("lookups/{code}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> UpdateLookup([FromRoute] string code, [FromBody] CountryLookupInput input, [FromServices] SvcCountryLookups svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.UpdateAsync(code, input, user.Subject(), ct));
    }

    [HttpPost("lookups/{code}/items")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> AddLookupItem([FromRoute] string code, [FromBody] CountryLookupItemInput input, [FromServices] SvcCountryLookups svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.AddItemAsync(code, input, user.Subject(), ct));
    }

    [HttpPut("lookups/{code}/items/{id:guid}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> UpdateLookupItem([FromRoute] string code, [FromRoute] Guid id, [FromBody] CountryLookupItemInput input, [FromServices] SvcCountryLookups svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.UpdateItemAsync(code, id, input, user.Subject(), ct));
    }

    [HttpPost("lookups/{code}/items/{id:guid}/retire")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> RetireLookupItem([FromRoute] string code, [FromRoute] Guid id, [FromServices] SvcCountryLookups svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.RetireItemAsync(code, id, user.Subject(), ct));
    }

    // Runs (ADR-038 C10): paged list without personal data, and one run with its history and saved facts.
    [HttpGet("workflow/runs")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> Search([FromQuery] string? product, [FromQuery] WorkflowStatus? status, [FromQuery] string? step, [FromQuery] string? from, [FromQuery] string? to, [FromQuery] int? page, [FromQuery] int? size, [FromServices] SvcWorkflowRuns svc, [FromServices] Vnti.Infra.Services.Settings.CountryDays days, CancellationToken ct)
    {
        // OP item 1: the country's local days, checked on the server.
        var range = await days.ParseAsync(from, to, ct);
        return Results.Ok(await svc.SearchAsync(new RunFilter(product, status, step, range?.From, range?.To, page, size), ct));
    }

    [HttpGet("workflow/runs/{id:guid}")]
    [RequiredPermission(Permissions.ApplicationsRead)]
    public async Task<IResult> GetRuns([FromRoute] Guid id, [FromServices] SvcWorkflowRuns svc, CancellationToken ct) =>
        Results.Ok(await svc.GetAsync(id, ct));

    // ADR-045 (AMAN parity): the library of products and blocks, packages, and control of a running case.
    [HttpGet("workflow/library/{kind}")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> ListLibrary([FromRoute] string kind, [FromQuery] bool? includeArchived, [FromQuery] string? classification, [FromServices] SvcWorkflowLibrary svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(kind, includeArchived ?? false, classification, ct));

    [HttpGet("workflow/library/{kind}/{code}/versions")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> Versions([FromRoute] string kind, [FromRoute] string code, [FromServices] SvcWorkflowLibrary svc, CancellationToken ct) =>
        Results.Ok(await svc.VersionsAsync(kind, code, ct));

    [HttpGet("workflow/classifications")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> Classifications([FromServices] SvcWorkflowLibrary svc, CancellationToken ct) =>
        Results.Ok(await svc.ClassificationsAsync(ct));

    [HttpPut("workflow/library/{kind}/{code}/classifications")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> SetClassifications([FromRoute] string kind, [FromRoute] string code, [FromBody] ClassificationsInput input, [FromServices] SvcWorkflowLibrary svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SetClassificationsAsync(kind, code, input.Classifications, user.Subject(), ct));
    }

    [HttpPost("workflow/library/{kind}/{code}/archive")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> SetArchived([FromRoute] string kind, [FromRoute] string code, [FromServices] SvcWorkflowLibrary svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SetArchivedAsync(kind, code, archived: true, user.Subject(), ct));
    }

    [HttpPost("workflow/library/{kind}/{code}/restore")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> SetArchivedRestore([FromRoute] string kind, [FromRoute] string code, [FromServices] SvcWorkflowLibrary svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SetArchivedAsync(kind, code, archived: false, user.Subject(), ct));
    }

    [HttpPost("workflow/packages/export")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> Export([FromBody] PackageExportInput input, [FromServices] SvcWorkflowPackages svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ExportAsync(input, user.Subject(), ct));
    }

    [HttpPost("workflow/packages/preview")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> Preview([FromBody] WorkflowPackage package, [FromServices] SvcWorkflowPackages svc, CancellationToken ct) =>
        Results.Ok(await svc.PreviewAsync(package, ct));

    [HttpPost("workflow/packages/import")]
    [RequiredPermission(Permissions.ProductsManage)]
    public async Task<IResult> Import([FromBody] PackageImportInput input, [FromServices] SvcWorkflowPackages svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ImportAsync(input, user.Subject(), ct));
    }
}
