using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Security;
using Vnti.Infra.Services.Identity;

namespace Vnti.Api.Common;

public sealed record ReasonInput(string Reason);

/// <summary>Node only: integration-client tokens may be used only from the client's allowed addresses.</summary>
public static class IntegrationClientGuard
{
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
        [property: System.Text.Json.Serialization.JsonPropertyName("client_secret")] string? ClientSecret,
        [property: System.Text.Json.Serialization.JsonPropertyName("totp")] string? Totp);

    public static async Task<(string? GrantType, string? ClientId, string? Secret, string? Totp)> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(cancellationToken);
            return (form["grant_type"], form["client_id"], form["client_secret"], form["totp"]);
        }

        try
        {
            var body = await System.Text.Json.JsonSerializer.DeserializeAsync<JsonBody>(request.Body, cancellationToken: cancellationToken);
            return (body?.GrantType, body?.ClientId, body?.ClientSecret, body?.Totp);
        }
        catch (System.Text.Json.JsonException)
        {
            return (null, null, null, null);
        }
    }
}
