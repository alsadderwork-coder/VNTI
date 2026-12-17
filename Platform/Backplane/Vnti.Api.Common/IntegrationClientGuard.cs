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

/// <summary>Node only: attribute rules (ABAC) on every call made with a staff or integration-client token.</summary>
public static class IntegrationClientGuard
{
    /// <summary>
    /// ADR-039 and ADR-055: every call made with a token is checked again here against the caller's attributes. An
    /// integration client must still be active, inside its access period and calling from one of its networks. A staff
    /// account must be inside its access period and, when it has networks, calling from one of them (the portal passes
    /// the browser's address, trusted only from ForwardedHeaders:TrustedNetworks). A refusal is audited and returns 403.
    /// </summary>
    public static IApplicationBuilder UseIntegrationClientGuard(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var subject = context.User.FindFirst("sub")?.Value ?? string.Empty;
            var integration = context.User.FindFirst(VntiClaims.Role)?.Value == Roles.Integration;
            string? refusal = null;
            if (integration || Guid.TryParse(subject, out _))
            {
                using var session = context.RequestServices.GetRequiredService<ISessionFactory>().OpenSession();
                var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
                var from = context.Connection.RemoteIpAddress;
                refusal = integration
                    ? await IntegrationRefusalAsync(session, subject, from, now, context.RequestAborted)
                    : await AccessResolver.AttributeRefusalAsync(session, Guid.Parse(subject), from, now, checkNetwork: true, context.RequestAborted);
            }

            if (refusal is not null)
            {
                await AccessDenial.AuditAsync(context, integration ? "integration-client.call-refused" : "abac.denied", refusal);
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
        }

        await next(context);
    });

    private static async Task<string?> IntegrationRefusalAsync(NHibernate.ISession session, string subject, System.Net.IPAddress? from, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!subject.StartsWith(SvcIntegrationClients.SubjectPrefix, StringComparison.Ordinal))
        {
            return "integration token without a client subject";
        }

        var clientId = subject[SvcIntegrationClients.SubjectPrefix.Length..];
        var client = await session.Query<IntegrationClient>().SingleOrDefaultAsync(c => c.ClientId == clientId, cancellationToken);
        return SvcIntegrationClients.Refusal(client, from, now);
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
