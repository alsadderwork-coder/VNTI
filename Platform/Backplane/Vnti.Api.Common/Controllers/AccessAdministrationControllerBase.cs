using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Settings;

namespace Vnti.Api.Common.Controllers;

public sealed record RiskTestInput(RiskMatrixSettings? Matrix, Dictionary<string, string?>? Facts);

public sealed record RiskTestResult(IReadOnlyList<string> Problems, RiskResult? Result);

/// <summary>Actions shared by the node and home mounts; the subclasses give the route and filters.</summary>
[ApiController]
public abstract class AccessAdministrationControllerBase : ControllerBase
{
    [HttpGet("roles")]
    [RequiredPermission(Permissions.RolesManage)]
    public async Task<IResult> List([FromServices] SvcRoles svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    [HttpGet("roles/catalogue")]
    [RequiredPermission(Permissions.RolesManage)]
    public IResult GetRolesCatalogue([FromServices] SvcRoles svc) =>
        Results.Ok(svc.Catalogue());

    [HttpGet("roles/assignable")]
    [RequiredPermission(Permissions.UsersManage)]
    public async Task<IResult> Assignable([FromServices] SvcRoles svc, CancellationToken ct) =>
        Results.Ok(await svc.AssignableAsync(ct));

    [HttpPut("roles/{code}")]
    [RequiredPermission(Permissions.RolesManage)]
    public async Task<IResult> Save([FromRoute] string code, [FromBody] RoleInput input, [FromServices] SvcRoles svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SaveAsync(code, input, user.Subject(), ct));
    }

    [HttpGet("users/{id:guid}/access")]
    [RequiredPermission(Permissions.RolesManage)]
    public async Task<IResult> Access([FromRoute] Guid id, [FromServices] SvcRoles svc, CancellationToken ct) =>
        Results.Ok(await svc.AccessAsync(id, ct));

    [HttpPut("users/{id:guid}/attributes")]
    [RequiredPermission(Permissions.RolesManage)]
    public async Task<IResult> SetAttributes([FromRoute] Guid id, [FromBody] AttributesInput input, [FromServices] SvcRoles svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.SetAttributesAsync(id, input, user.Subject(), ct));
    }

    [HttpPost("users/{id:guid}/exceptions")]
    [RequiredPermission(Permissions.RolesManage)]
    public async Task<IResult> AddOverride([FromRoute] Guid id, [FromBody] OverrideInput input, [FromServices] SvcRoles svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.AddOverrideAsync(id, input, user.Subject(), ct));
    }

    [HttpPost("users/{id:guid}/exceptions/{exceptionId:guid}/revoke")]
    [RequiredPermission(Permissions.RolesManage)]
    public async Task<IResult> RevokeOverride([FromRoute] Guid id, [FromRoute] Guid exceptionId, [FromServices] SvcRoles svc, CancellationToken ct)
    {
        var user = User;
        await svc.RevokeOverrideAsync(id, exceptionId, user.Subject(), ct);
        return Results.NoContent();
    }

    [HttpGet("settings")]
    [RequiredPermission(Permissions.SettingsManage)]
    public async Task<IResult> ListSettings([FromServices] SvcCountrySettings svc, CancellationToken ct) =>
        Results.Ok(await svc.ListAsync(ct));

    /// <summary>ADR-055: runs a risk matrix (saved or not) against sample facts, for the builder's live test.</summary>
    [HttpPost("settings/risk/test")]
    [RequiredPermission(Permissions.SettingsManage)]
    public IResult TestRisk([FromBody] RiskTestInput input)
    {
        var matrix = input.Matrix ?? RiskMatrixSettings.Empty;
        var problems = RiskEvaluator.Validate(matrix);
        return problems.Count > 0
            ? Results.Ok(new RiskTestResult(problems, null))
            : Results.Ok(new RiskTestResult([], RiskEvaluator.Evaluate(matrix, input.Facts ?? new Dictionary<string, string?>())));
    }

    /// <summary>ADR-093: the workflows and connections a country's settings may name; empty for a deployment without them.</summary>
    [HttpGet("settings/choices")]
    [RequiredPermission(Permissions.SettingsManage)]
    public async Task<IResult> Choices(CancellationToken ct) =>
        Results.Ok(HttpContext.RequestServices.GetService(typeof(SvcSettingsChoices)) is SvcSettingsChoices choices ? await choices.GetAsync(ct) : new SettingsChoices([], [], []));

    [HttpGet("settings/{id:guid}")]
    [RequiredPermission(Permissions.SettingsManage)]
    public async Task<IResult> Get([FromRoute] Guid id, [FromServices] SvcCountrySettings svc, CancellationToken ct) =>
        Results.Ok(await svc.GetAsync(id, ct));

    [HttpPost("settings")]
    [RequiredPermission(Permissions.SettingsManage)]
    public async Task<IResult> CreateDraft([FromBody] CountrySettingsInput input, [FromServices] SvcCountrySettings svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.CreateDraftAsync(input, user.Subject(), ct));
    }

    [HttpPut("settings/{id:guid}")]
    [RequiredPermission(Permissions.SettingsManage)]
    public async Task<IResult> UpdateDraft([FromRoute] Guid id, [FromBody] CountrySettingsInput input, [FromServices] SvcCountrySettings svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.UpdateDraftAsync(id, input, user.Subject(), ct));
    }

    [HttpPost("settings/{id:guid}/submit")]
    [RequiredPermission(Permissions.SettingsManage)]
    public async Task<IResult> Submit([FromRoute] Guid id, [FromServices] SvcCountrySettings svc, CancellationToken ct)
    {
        var user = User;
        if (HttpContext.RequestServices.GetService(typeof(SvcSettingsChoices)) is SvcSettingsChoices choices)
        {
            await choices.RequireUsableAsync((await svc.GetAsync(id, ct)).Body, ct);
        }

        return Results.Ok(await svc.SubmitAsync(id, user.Subject(), ct));
    }

    [HttpPost("settings/{id:guid}/activate")]
    [RequiredPermission(Permissions.SettingsManage)]
    public async Task<IResult> Activate([FromRoute] Guid id, [FromServices] SvcCountrySettings svc, CancellationToken ct)
    {
        var user = User;
        var activated = await svc.ActivateAsync(id, user.Subject(), ct);

        // ADR-049 decision 9: a node publishes its submission preferences to the home services in its country profile.
        if (HttpContext.RequestServices.GetService(typeof(Vnti.Infra.Services.Exchange.SvcCountryProfile)) is Vnti.Infra.Services.Exchange.SvcCountryProfile profile)
        {
            await profile.PublishAsync(ct, activated.Body);
        }

        return Results.Ok(activated);
    }

    [HttpPost("settings/{id:guid}/return")]
    [RequiredPermission(Permissions.SettingsManage)]
    public async Task<IResult> Return([FromRoute] Guid id, [FromBody] ReasonInput input, [FromServices] SvcCountrySettings svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.ReturnAsync(id, input.Reason, user.Subject(), ct));
    }

    [HttpPost("settings/{id:guid}/duplicate")]
    [RequiredPermission(Permissions.SettingsManage)]
    public async Task<IResult> Duplicate([FromRoute] Guid id, [FromServices] SvcCountrySettings svc, CancellationToken ct)
    {
        var user = User;
        return Results.Ok(await svc.DuplicateAsync(id, user.Subject(), ct));
    }
}
