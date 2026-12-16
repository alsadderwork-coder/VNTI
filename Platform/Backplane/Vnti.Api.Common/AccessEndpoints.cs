using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Settings;

namespace Vnti.Api.Common;

public sealed record ReasonInput(string Reason);

/// <summary>
/// Role editor, per-person exceptions and versioned portal settings (ADR-039). Shared by the home (platform staff)
/// and each node (officers); each works on its own store only.
/// </summary>
public static class AccessEndpoints
{
    public static void MapAccessAdministration(this RouteGroupBuilder group)
    {
        group.MapGet("/roles", async (SvcRoles svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(ct)))
            .RequirePermission(Permissions.RolesManage);
        group.MapGet("/roles/catalogue", (SvcRoles svc) => Results.Ok(svc.Catalogue()))
            .RequirePermission(Permissions.RolesManage);
        group.MapGet("/roles/assignable", async (SvcRoles svc, CancellationToken ct) => Results.Ok(await svc.AssignableAsync(ct)))
            .RequirePermission(Permissions.UsersManage);
        group.MapPut("/roles/{code}", async (string code, RoleInput input, ClaimsPrincipal user, SvcRoles svc, CancellationToken ct) =>
            Results.Ok(await svc.SaveAsync(code, input, user.Subject(), ct)))
            .RequirePermission(Permissions.RolesManage);
        group.MapGet("/users/{id:guid}/access", async (Guid id, SvcRoles svc, CancellationToken ct) => Results.Ok(await svc.AccessAsync(id, ct)))
            .RequirePermission(Permissions.RolesManage);
        group.MapPost("/users/{id:guid}/exceptions", async (Guid id, OverrideInput input, ClaimsPrincipal user, SvcRoles svc, CancellationToken ct) =>
            Results.Ok(await svc.AddOverrideAsync(id, input, user.Subject(), ct)))
            .RequirePermission(Permissions.RolesManage);
        group.MapPost("/users/{id:guid}/exceptions/{exceptionId:guid}/revoke", async (Guid id, Guid exceptionId, ClaimsPrincipal user, SvcRoles svc, CancellationToken ct) =>
        {
            await svc.RevokeOverrideAsync(id, exceptionId, user.Subject(), ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.RolesManage);

        group.MapGet("/settings", async (SvcCountrySettings svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(ct)))
            .RequirePermission(Permissions.SettingsManage);
        group.MapGet("/settings/{id:guid}", async (Guid id, SvcCountrySettings svc, CancellationToken ct) => Results.Ok(await svc.GetAsync(id, ct)))
            .RequirePermission(Permissions.SettingsManage);
        group.MapPost("/settings", async (CountrySettingsInput input, ClaimsPrincipal user, SvcCountrySettings svc, CancellationToken ct) =>
            Results.Ok(await svc.CreateDraftAsync(input, user.Subject(), ct)))
            .RequirePermission(Permissions.SettingsManage);
        group.MapPut("/settings/{id:guid}", async (Guid id, CountrySettingsInput input, ClaimsPrincipal user, SvcCountrySettings svc, CancellationToken ct) =>
            Results.Ok(await svc.UpdateDraftAsync(id, input, user.Subject(), ct)))
            .RequirePermission(Permissions.SettingsManage);
        group.MapPost("/settings/{id:guid}/submit", async (Guid id, ClaimsPrincipal user, SvcCountrySettings svc, CancellationToken ct) =>
            Results.Ok(await svc.SubmitAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.SettingsManage);
        group.MapPost("/settings/{id:guid}/activate", async (Guid id, ClaimsPrincipal user, SvcCountrySettings svc, CancellationToken ct) =>
            Results.Ok(await svc.ActivateAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.SettingsManage);
        group.MapPost("/settings/{id:guid}/return", async (Guid id, ReasonInput input, ClaimsPrincipal user, SvcCountrySettings svc, CancellationToken ct) =>
            Results.Ok(await svc.ReturnAsync(id, input.Reason, user.Subject(), ct)))
            .RequirePermission(Permissions.SettingsManage);
        group.MapPost("/settings/{id:guid}/duplicate", async (Guid id, ClaimsPrincipal user, SvcCountrySettings svc, CancellationToken ct) =>
            Results.Ok(await svc.DuplicateAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.SettingsManage);
    }

    /// <summary>ADR-039: integration clients of a node. Created by one administrator, approved by a second.</summary>
    public static void MapIntegrationClients(this RouteGroupBuilder group)
    {
        group.MapGet("/integration-clients", async (SvcIntegrationClients svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(ct)))
            .RequirePermission(Permissions.IntegrationClientsManage);
        group.MapPost("/integration-clients", async (IntegrationClientInput input, ClaimsPrincipal user, SvcIntegrationClients svc, CancellationToken ct) =>
            Results.Ok(await svc.CreateAsync(input, user.Subject(), ct)))
            .RequirePermission(Permissions.IntegrationClientsManage);
        group.MapPut("/integration-clients/{id:guid}", async (Guid id, IntegrationClientInput input, ClaimsPrincipal user, SvcIntegrationClients svc, CancellationToken ct) =>
            Results.Ok(await svc.UpdateAsync(id, input, user.Subject(), ct)))
            .RequirePermission(Permissions.IntegrationClientsManage);
        group.MapPost("/integration-clients/{id:guid}/approve", async (Guid id, ClaimsPrincipal user, SvcIntegrationClients svc, CancellationToken ct) =>
            Results.Ok(await svc.ApproveAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.IntegrationClientsManage);
        group.MapPost("/integration-clients/{id:guid}/suspend", async (Guid id, ReasonInput input, ClaimsPrincipal user, SvcIntegrationClients svc, CancellationToken ct) =>
            Results.Ok(await svc.SuspendAsync(id, input.Reason, user.Subject(), ct)))
            .RequirePermission(Permissions.IntegrationClientsManage);
        group.MapPost("/integration-clients/{id:guid}/reinstate", async (Guid id, ClaimsPrincipal user, SvcIntegrationClients svc, CancellationToken ct) =>
            Results.Ok(await svc.ReinstateAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.IntegrationClientsManage);
        group.MapPost("/integration-clients/{id:guid}/rotate-secret", async (Guid id, ClaimsPrincipal user, SvcIntegrationClients svc, CancellationToken ct) =>
            Results.Ok(await svc.RotateSecretAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.IntegrationClientsManage);
    }

    /// <summary>Anonymous: the active branding, for the sign-in pages. Holds nothing but public look and wording.</summary>
    public static void MapPublicBranding(this IEndpointRouteBuilder app) =>
        app.MapGet("/settings/v1/branding", async (SvcCountrySettings svc, CancellationToken ct) =>
        {
            var (body, version) = await svc.ActiveAsync(ct);
            return Results.Ok(new { version, branding = body.Branding });
        }).AllowAnonymous().WithUnitOfWork();

    /// <summary>
    /// ADR-039: every call made with an integration client's token is checked again here: the client must still be
    /// active and the caller's address in its networks. A refusal is audited with the address and returns 403.
    /// </summary>
    public static IApplicationBuilder UseIntegrationClientGuard(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (context.User.Identity?.IsAuthenticated == true && context.User.FindFirst(VntiClaims.Role)?.Value == Roles.Integration)
        {
            var subject = context.User.FindFirst("sub")?.Value ?? string.Empty;
            string? refusal;
            using (var session = context.RequestServices.GetRequiredService<ISessionFactory>().OpenSession())
            {
                refusal = await IntegrationRefusalAsync(session, subject, context.Connection.RemoteIpAddress, context.RequestAborted);
            }

            if (refusal is not null)
            {
                await AccessDenial.AuditAsync(context, "integration-client.call-refused", refusal);
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
        }

        await next(context);
    });

    private static async Task<string?> IntegrationRefusalAsync(NHibernate.ISession session, string subject, System.Net.IPAddress? from, CancellationToken cancellationToken)
    {
        if (!subject.StartsWith(SvcIntegrationClients.SubjectPrefix, StringComparison.Ordinal))
        {
            return "integration token without a client subject";
        }

        var clientId = subject[SvcIntegrationClients.SubjectPrefix.Length..];
        var client = await session.Query<IntegrationClient>().SingleOrDefaultAsync(c => c.ClientId == clientId, cancellationToken);
        return client is null ? "unknown client"
            : client.Status != IntegrationClientStatus.Active ? $"client is {client.Status}"
            : !SvcIntegrationClients.Allowed(client, from) ? $"address {from?.ToString() ?? "unknown"} is not in the client's networks"
            : null;
    }
}

/// <summary>Reads a client-credentials request sent as a form (RFC 6749 4.4) or as JSON.</summary>
public static class IntegrationTokenRequest
{
    private sealed record JsonBody(
        [property: System.Text.Json.Serialization.JsonPropertyName("grant_type")] string? GrantType,
        [property: System.Text.Json.Serialization.JsonPropertyName("client_id")] string? ClientId,
        [property: System.Text.Json.Serialization.JsonPropertyName("client_secret")] string? ClientSecret);

    public static async Task<(string? GrantType, string? ClientId, string? Secret)> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(cancellationToken);
            return (form["grant_type"], form["client_id"], form["client_secret"]);
        }

        try
        {
            var body = await System.Text.Json.JsonSerializer.DeserializeAsync<JsonBody>(request.Body, cancellationToken: cancellationToken);
            return (body?.GrantType, body?.ClientId, body?.ClientSecret);
        }
        catch (System.Text.Json.JsonException)
        {
            return (null, null, null);
        }
    }
}
