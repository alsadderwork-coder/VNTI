using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Workflow;
using Vnti.Core.Domain.Enums;
using Vnti.Di;
using Vnti.Infra.EventHandlers;
using Vnti.Infra.Security.Tokens;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Api.Integration.Endpoints;

public sealed record MovementFeed<T>(IReadOnlyList<T> Items);

/// <summary>
/// The routes outside systems call on a National Node (ADR-044): relying-party and integration-client tokens,
/// provider callbacks (payments, national revocations, identity sessions) and movement feeds. Each is
/// authenticated by its own signature or client credentials; none takes a traveller or officer token.
/// </summary>
public static class NodeIntegrationEndpoints
{
    public static void MapNodeIntegrationEndpoints(this WebApplication app)
    {
        // Relying-party token endpoint (RFC 7523 private_key_jwt, client credentials).
        app.MapPost("/verification/v1/token", async ([FromForm(Name = "grant_type")] string? grantType, [FromForm(Name = "client_assertion_type")] string? assertionType, [FromForm(Name = "client_assertion")] string? assertion, SvcVerification svc, SvcAccessToken tokens, CancellationToken ct) =>
        {
            if (grantType != "client_credentials")
            {
                return Results.BadRequest(new { error = "unsupported_grant_type" });
            }

            var (token, error) = await svc.ExchangeAsync(assertionType, assertion, ct);
            return token is null
                ? Results.Json(new { error }, statusCode: StatusCodes.Status401Unauthorized)
                : Results.Ok(new { access_token = token, token_type = "Bearer", expires_in = (int)tokens.Lifetime.TotalSeconds });
        }).AllowAnonymous().DisableAntiforgery().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);

        // Payment provider webhook: authenticated by HMAC signature, not by a token.
        app.MapPost("/payments/v1/webhook", async (HttpContext http, SvcPayments payments, CancellationToken ct) =>
        {
            using var reader = new StreamReader(http.Request.Body);
            var body = await reader.ReadToEndAsync(ct);
            if (!payments.VerifySignature(http.Request.Headers[SvcPayments.SignatureHeader], body))
            {
                await AccessDenial.AuditAsync(http, "payment.webhook-rejected", "signature missing, wrong or outside tolerance");
                return Results.Unauthorized();
            }

            var webhook = JsonSerializer.Deserialize<PaymentWebhook>(body, Infra.Messaging.Outbox.JsonOptions);
            if (webhook is null)
            {
                return Results.BadRequest();
            }

            await payments.ApplyAsync(webhook, body, ct);
            return Results.Ok();
        }).AllowAnonymous().WithUnitOfWork();

        // National ETA or eVisa system callback (ADR-033 R2): a national revocation, authenticated by HMAC signature.
        app.MapPost("/national/v1/revocations", async (HttpContext http, SvcNationalAuthorisation national, SvcAuthorisations authorisations, CancellationToken ct) =>
        {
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
        }).AllowAnonymous().WithUnitOfWork();


        // ADR-039: integration client token (client credentials), refused outside the client's networks.
        app.MapPost("/integration/v1/token", async (HttpContext http, SvcIntegrationClients clients, CancellationToken ct) =>
        {
            var (grantType, clientId, secret) = await IntegrationTokenRequest.ReadAsync(http.Request, ct);
            if (grantType != "client_credentials")
            {
                return Results.BadRequest(new { error = "unsupported_grant_type" });
            }

            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(secret))
            {
                return Results.BadRequest(new { error = "invalid_request" });
            }

            var token = await clients.TokenAsync(clientId, secret, http.Connection.RemoteIpAddress, ct);
            return token is null
                ? Results.Json(new { error = "invalid_client" }, statusCode: StatusCodes.Status401Unauthorized)
                : Results.Ok(new { access_token = token.AccessToken, token_type = "Bearer", expires_in = token.ExpiresInSeconds, scope = string.Join(' ', token.Scopes) });
        }).AllowAnonymous().DisableAntiforgery().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);

        // Movement feeds (FR-MOV): border system, carrier API and PNR, authenticated by HMAC signature.
        app.MapPost("/movement/v1/border-events", (HttpContext http, SvcMovement svc, CancellationToken ct) =>
            MovementFeedAsync<BorderEventInput>(http, svc, "movement.border-feed-rejected", svc.IngestBorderEventsAsync, ct)).AllowAnonymous().WithUnitOfWork();
        app.MapPost("/movement/v1/airline-events", (HttpContext http, SvcMovement svc, CancellationToken ct) =>
            MovementFeedAsync<AirlineEventInput>(http, svc, "movement.carrier-feed-rejected", svc.IngestAirlineEventsAsync, ct)).AllowAnonymous().WithUnitOfWork();
        app.MapPost("/movement/v1/bookings", (HttpContext http, SvcMovement svc, CancellationToken ct) =>
            MovementFeedAsync<BookingInput>(http, svc, "movement.pnr-feed-rejected", svc.IngestBookingsAsync, ct)).AllowAnonymous().WithUnitOfWork();

        app.MapWorkflowCallbacks();
    }

    private static readonly JsonSerializerOptions FeedJson = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private static async Task<IResult> MovementFeedAsync<T>(HttpContext http, SvcMovement svc, string rejectedAction, Func<IReadOnlyList<T>, CancellationToken, Task<IngestResult>> ingest, CancellationToken ct)
    {
        using var reader = new StreamReader(http.Request.Body);
        var body = await reader.ReadToEndAsync(ct);
        if (!svc.VerifySignature(http.Request.Headers[SvcMovement.SignatureHeader], body))
        {
            await AccessDenial.AuditAsync(http, rejectedAction, "signature missing, wrong or outside tolerance");
            return Results.Unauthorized();
        }

        var feed = JsonSerializer.Deserialize<MovementFeed<T>>(body, FeedJson);
        return feed?.Items is { Count: > 0 and <= 500 } items ? Results.Ok(await ingest(items, ct)) : Results.BadRequest();
    }
}
