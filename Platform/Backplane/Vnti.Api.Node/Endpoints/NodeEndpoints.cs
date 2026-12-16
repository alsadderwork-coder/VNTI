using Vnti.Infra.Services.Workflow;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Workflow;
using Vnti.Core.Domain.Applications;
using Vnti.Core.Domain.Authorisations;
using Vnti.Core.Domain.Identity;
using Vnti.Core.Domain.Movement;
using Vnti.Core.Services;
using Vnti.Core.Services.Audit;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Security;
using Vnti.Di;
using Vnti.Infra.Security.Tokens;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Node;

namespace Vnti.Api.Node.Endpoints;

public sealed record SignInRequest(string Email, string Password);

public sealed record MovementFeed<T>(IReadOnlyList<T> Items);

public sealed record DiscrepancyReviewRequest(bool Establish, string Note);

public sealed record StayExtensionRequest(int Days, string Reason);

public sealed record RefreshRequest(string RefreshToken);

public sealed record ProductRequest(string ProductCode, string Name, JsonElement Definition);

public sealed record ProductUpdateRequest(string Name, JsonElement Definition);

public sealed record ReasonRequest(string Reason);

public sealed record PublishRequest(string? ChangeNote);

public sealed record RefundInput(decimal Amount, string Reason);

public sealed record LegalHoldRequest(bool Hold, string Reason);

/// <summary>An information request; without a reply time the country settings' default applies (ADR-039).</summary>
public sealed record RfiRequest(string Question, int? RespondWithinDays);

public sealed record AdapterDecisionInput(bool Approve, string? Note);

public sealed record AuthorisationStatusRequest(AuthorisationStatus Status, string Reason);

public sealed record VerifierRequest(string ClientId, string Name, string ClaimSet, JsonElement PublicJwk);

/// <summary>National Node HTTP API. Officer and verifier endpoints sit under /api/countries/{countryCode}.</summary>
public static class NodeEndpoints
{
    public static void MapNodeEndpoints(this WebApplication app)
    {
        // Officer sign-in (ADR-020). Anonymous, rate limited, audited.
        var auth = app.MapGroup("/auth/v1").AllowAnonymous().WithUnitOfWork().RequireRateLimiting(DependencyRegister.SignInRateLimit);
        auth.MapPost("/login", async (SignInRequest request, SvcAccountAuth svc, CancellationToken ct) =>
            ApiPipeline.ToSignInResponse(await svc.SignInAsync(request.Email, request.Password, AccountKind.Officer, ct)));
        auth.MapPost("/refresh", async (RefreshRequest request, SvcAccountAuth svc, CancellationToken ct) =>
            ApiPipeline.ToSignInResponse(await svc.RefreshAsync(request.RefreshToken, ct)));
        auth.MapPost("/logout", async (RefreshRequest request, SvcAccountAuth svc, CancellationToken ct) =>
        {
            await svc.SignOutAsync(request.RefreshToken, ct);
            return Results.NoContent();
        });
        auth.MapAcceptInvitation("/accept-invitation");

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

        app.MapWorkflowCallbacks();
        app.MapPublicBranding();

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

        var country = app.MapCountryGroup().WithUnitOfWork();

        // Country staff administration (FR-ADM-001): officers of this node only.
        country.MapStaffAdministration();
        // ADR-039: editable roles, per-user exceptions and versioned country settings.
        country.MapAccessAdministration();
        country.MapIntegrationClients();

        // ADR-033 R3: the legal-basis register and what still blocks go-live.
        country.MapGet("/legal-basis", (SvcProducts products) => Results.Ok(products.LegalBasis()))
            .RequirePermission(Permissions.ProductsManage);

        country.MapGet("/movement/discrepancies", async (DiscrepancyStatus? status, SvcMovement svc, CancellationToken ct) => Results.Ok(await svc.DiscrepanciesAsync(status, ct)))
            .RequirePermission(Permissions.ApplicationsRead);
        country.MapGet("/movement/authorisations/{number}", async (string number, ClaimsPrincipal user, SvcMovement svc, CancellationToken ct) =>
            Results.Ok(await svc.HistoryAsync(number, user.Subject(), ct)))
            .RequirePermission(Permissions.ApplicationsRead);
        country.MapPost("/movement/discrepancies/{id:guid}/review", async (Guid id, DiscrepancyReviewRequest input, ClaimsPrincipal user, SvcMovement svc, CancellationToken ct) =>
            Results.Ok(await svc.ReviewAsync(id, input.Establish, input.Note, user.Subject(), ct)))
            .RequirePermission(Permissions.AuthorisationsManage);
        country.MapPost("/authorisations/{id:guid}/stay-extension", async (Guid id, StayExtensionRequest input, ClaimsPrincipal user, SvcMovement svc, CancellationToken ct) =>
        {
            await svc.GrantExtensionAsync(id, input.Days, input.Reason, user.Subject(), ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.AuthorisationsManage);

        country.MapGet("/me", async (ClaimsPrincipal user, SvcAccountAuth svc, CancellationToken ct) =>
            await svc.GetAsync(user.AccountId(), ct) is { } account ? Results.Ok(account) : Results.NotFound())
            .RequirePermission(Permissions.ApplicationsRead);

        // Paged when page is given: the body stays a list and X-Total-Count carries the total (compatible with older clients).
        country.MapGet("/applications", async (ApplicationStatus? status, int? page, int? size, HttpResponse response, SvcCaseReview svc, CancellationToken ct) =>
        {
            var (items, total) = await svc.QueuePageAsync(status, page ?? 1, size ?? 200, ct);
            response.Headers["X-Total-Count"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Results.Ok(items);
        })
            .RequirePermission(Permissions.ApplicationsRead);
        country.MapGet("/applications/{id:guid}", async (Guid id, ClaimsPrincipal user, SvcCaseReview svc, CancellationToken ct) =>
            Results.Ok(await svc.GetAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.ApplicationsRead);
        // ADR-040: one document received with the application, audited; served as a download, never rendered inline.
        country.MapGet("/applications/{id:guid}/attachments/{attachmentId:guid}", async (Guid id, Guid attachmentId, ClaimsPrincipal user, SvcCaseReview svc, CancellationToken ct) =>
        {
            var (fileName, mediaType, content) = await svc.OpenAttachmentAsync(id, attachmentId, user.Subject(), ct);
            return Results.File(content, mediaType, fileName);
        }).RequirePermission(Permissions.ApplicationsRead);
        // ADR-041: pre-travel checks of trips the traveller declared under this application.
        country.MapGet("/applications/{id:guid}/trips", async (Guid id, SvcTripChecks svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(id, ct)))
            .RequirePermission(Permissions.ApplicationsRead);
        // Retention (FR-AUD-004): the destination's policy, and legal holds on individual cases.
        country.MapGet("/retention", async (SvcCaseRetention svc, CancellationToken ct) => Results.Ok(await svc.PolicyAsync(ct)))
            .RequirePermission(Permissions.ReportsRead);
        country.MapPost("/applications/{id:guid}/legal-hold", async (Guid id, LegalHoldRequest input, ClaimsPrincipal user, SvcCaseRetention svc, CancellationToken ct) =>
        {
            await svc.SetLegalHoldAsync(id, input.Hold, input.Reason, user.Subject(), ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.AuthorisationsManage);
        country.MapPost("/applications/{id:guid}/claim", async (Guid id, ClaimsPrincipal user, SvcCaseReview svc, CancellationToken ct) =>
        {
            await svc.ClaimAsync(id, user.Subject(), user.RoleOf(), ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ApplicationsDecide);
        country.MapPost("/applications/{id:guid}/decision", async (Guid id, DecisionInput input, ClaimsPrincipal user, SvcCaseReview svc, CancellationToken ct) =>
        {
            await svc.DecideAsync(id, input, user.Subject(), ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ApplicationsDecide);
        country.MapWorkflowEndpoints();
        country.MapPost("/applications/{id:guid}/information-requests", async (Guid id, RfiRequest input, ClaimsPrincipal user, SvcCaseReview svc, Vnti.Infra.Services.Settings.SvcCountrySettings settings, CancellationToken ct) =>
        {
            var days = input.RespondWithinDays is > 0 ? input.RespondWithinDays.Value
                : (await settings.ActiveAsync(ct)).Body.CaseHandling?.RfiDefaultDays ?? new Vnti.Infra.Services.Settings.CaseHandlingSettings().RfiDefaultDays;
            await svc.RequestInformationAsync(id, input.Question, days, user.Subject(), ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ApplicationsDecide);

        country.MapGet("/authorisations", async (int? page, int? size, HttpResponse response, SvcAuthorisations svc, CancellationToken ct) =>
        {
            var (items, total) = await svc.ListPageAsync(page ?? 1, size ?? 200, ct);
            response.Headers["X-Total-Count"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Results.Ok(items);
        })
            .RequirePermission(Permissions.AuthorisationsManage);
        country.MapPost("/authorisations/{id:guid}/status", async (Guid id, AuthorisationStatusRequest input, ClaimsPrincipal user, SvcAuthorisations svc, CancellationToken ct) =>
        {
            await svc.ChangeStatusAsync(id, input.Status, user.Subject(), input.Reason, ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.AuthorisationsManage);

        country.MapGet("/products", async (SvcProducts svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(ct)))
            .RequirePermission(Permissions.ProductsManage);
        // ADR-040: fee breakdown with the platform fee, priced by the quote calculator.
        country.MapGet("/products/fees", async (SvcProducts svc, CancellationToken ct) => Results.Ok(await svc.FeesAsync(null, ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapGet("/products/{id:guid}/fees", async (Guid id, SvcProducts svc, CancellationToken ct) => Results.Ok((await svc.FeesAsync(id, ct))[0]))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/products", async (ProductRequest input, ClaimsPrincipal user, SvcProducts svc, CancellationToken ct) =>
            Results.Ok(await svc.CreateDraftAsync(input.ProductCode, input.Name, input.Definition.GetRawText(), user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPut("/products/{id:guid}", async (Guid id, ProductUpdateRequest input, ClaimsPrincipal user, SvcProducts svc, CancellationToken ct) =>
            Results.Ok(await svc.UpdateDraftAsync(id, input.Name, input.Definition.GetRawText(), user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        // ADR-038 C9: the submitter says what changed; the approver reads it before publishing.
        country.MapPost("/products/{id:guid}/publish", async (Guid id, PublishRequest? input, ClaimsPrincipal user, SvcProducts svc, CancellationToken ct) =>
            Results.Ok(await svc.RequestPublicationAsync(id, user.Subject(), input?.ChangeNote, ct)))
            .RequirePermission(Permissions.ProductsManage);

        // FR-POL-010: synthetic cases against this version and the published one, before publication.
        country.MapPost("/products/{id:guid}/simulate", async (Guid id, ClaimsPrincipal user, SvcProducts svc, CancellationToken ct) =>
            Results.Ok(await svc.SimulateAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/products/{id:guid}/approve", async (Guid id, ClaimsPrincipal user, SvcProducts svc, CancellationToken ct) =>
            Results.Ok(await svc.ApprovePublicationAsync(id, user.Subject(), ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/products/{id:guid}/return", async (Guid id, ReasonRequest input, ClaimsPrincipal user, SvcProducts svc, CancellationToken ct) =>
            Results.Ok(await svc.ReturnToDraftAsync(id, user.Subject(), input.Reason, ct)))
            .RequirePermission(Permissions.ProductsManage);
        country.MapPost("/products/republish", async (SvcProducts svc, CancellationToken ct) => Results.Ok(new { announced = await svc.RepublishAllAsync(ct) }))
            .RequirePermission(Permissions.ProductsManage);

        // Refunds (FR-PAY-006): asked by a supervisor, confirmed by the provider's webhook.
        country.MapPost("/applications/{id:guid}/payment/refund", async (Guid id, RefundInput input, ClaimsPrincipal user, SvcPayments svc, CancellationToken ct) =>
        {
            var order = await svc.RequestRefundAsync(id, input.Amount, input.Reason, user.Subject(), ct);
            return Results.Ok(new { order.Status, order.Amount, order.Currency, order.RefundedAmount, order.RefundRequestedAmount });
        })
            .RequirePermission(Permissions.PaymentsRefund);

        // Integration adapter declarations of this node (FR-INT-003): what leaves the country, where, and for how long.
        country.MapGet("/integrations", (Vnti.Infra.Providers.AdapterRegistry adapters) => Results.Ok(adapters.Declarations))
            .RequirePermission(Permissions.ReportsRead);
        // FR-ADM-001: adapter settings from the portal, applied only after a second administrator approves.
        country.MapGet("/integrations/settings", async (SvcAdapterSettings svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(ct)))
            .RequirePermission(Permissions.IntegrationsManage);
        country.MapPost("/integrations/{adapterId}/settings", async (string adapterId, AdapterSettingInput input, ClaimsPrincipal user, SvcAdapterSettings svc, CancellationToken ct) =>
            Results.Ok(await svc.ProposeAsync(adapterId, input, user.Subject(), ct)))
            .RequirePermission(Permissions.IntegrationsManage);
        country.MapPost("/integrations/settings/{changeId:guid}/decide", async (Guid changeId, AdapterDecisionInput input, ClaimsPrincipal user, SvcAdapterSettings svc, CancellationToken ct) =>
            Results.Ok(await svc.DecideAsync(changeId, input.Approve, input.Note, user.Subject(), ct)))
            .RequirePermission(Permissions.IntegrationsManage);
        // FR-INT-007: health of each outbound adapter of this deployment, from recorded call outcomes.
        country.MapGet("/integrations/health", async (Vnti.Infra.Providers.AdapterRegistry adapters, Vnti.Infra.Providers.AdapterHealthRecorder health, CancellationToken ct) =>
            Results.Ok(await health.ReadAsync(adapters.Declarations.Where(d => d.Direction == "outbound").Select(d => d.Id), ct))).RequirePermission(Permissions.ReportsRead);

        // Carrier check service level and fallback (FR-CRE-012), published to the home.
        country.MapGet("/carrier-policy", async (SvcCarrierPolicy svc, CancellationToken ct) => Results.Ok(await svc.GetAsync(ct)))
            .RequirePermission(Permissions.VerifiersManage);
        country.MapPost("/carrier-policy", async (CarrierPolicyInput input, ClaimsPrincipal user, SvcCarrierPolicy svc, CancellationToken ct) =>
            Results.Ok(await svc.SaveAsync(input, user.Subject(), ct)))
            .RequirePermission(Permissions.VerifiersManage);

        // Traveller notification templates (FR-NOT-002, FR-ADM-001).
        country.MapGet("/notification-templates", async (SvcNotificationTemplates svc, CancellationToken ct) => Results.Ok(await svc.CatalogueAsync(ct)))
            .RequirePermission(Permissions.NotificationsManage);
        country.MapGet("/notification-templates/history", async (string eventKey, string language, string channel, SvcNotificationTemplates svc, CancellationToken ct) =>
            Results.Ok(await svc.HistoryAsync(eventKey, language, channel, ct)))
            .RequirePermission(Permissions.NotificationsManage);
        country.MapPost("/notification-templates", async (NotificationTemplateInput input, ClaimsPrincipal user, SvcNotificationTemplates svc, CancellationToken ct) =>
            Results.Ok(await svc.SaveAsync(input, user.Subject(), ct)))
            .RequirePermission(Permissions.NotificationsManage);

        country.MapGet("/verifiers", async (SvcVerification svc, CancellationToken ct) => Results.Ok(await svc.ListAsync(ct)))
            .RequirePermission(Permissions.VerifiersManage);
        country.MapPost("/verifiers", async (VerifierRequest input, ClaimsPrincipal user, SvcVerification svc, CancellationToken ct) =>
            Results.Ok(await svc.RegisterAsync(input.ClientId, input.Name, input.ClaimSet, input.PublicJwk.GetRawText(), user.Subject(), ct)))
            .RequirePermission(Permissions.VerifiersManage);
        country.MapPost("/verification/check", async (VerificationRequest input, ClaimsPrincipal user, SvcVerification svc, CancellationToken ct) =>
            Results.Ok(await svc.CheckAsync(user.Subject(), user.FindFirst(VntiClaims.ClaimSet)?.Value ?? ClaimSets.Carrier, input, ct)))
            .RequirePermission(Permissions.VerifyAuthorisation);

        // Wallet presentations (OpenID4VP 1.0): the verifier shows the request as a QR code and polls the outcome.
        country.MapPost("/presentations", async (ClaimsPrincipal user, SvcPresentations svc, CancellationToken ct) =>
            Results.Ok(await svc.StartAsync(user.Subject(), user.FindFirst(VntiClaims.ClaimSet)?.Value ?? ClaimSets.Carrier, ct)))
            .RequirePermission(Permissions.VerifyAuthorisation);
        country.MapGet("/presentations/{id:guid}", async (Guid id, ClaimsPrincipal user, SvcPresentations svc, CancellationToken ct) =>
            Results.Ok(await svc.GetAsync(user.Subject(), id, ct)))
            .RequirePermission(Permissions.VerifyAuthorisation);

        // Screening hits and their resolution (FR-SEC-002, 004).
        country.MapPost("/applications/{id:guid}/screening-hits/{hitId:guid}/resolve", async (Guid id, Guid hitId, ScreeningResolutionInput input, ClaimsPrincipal user, SvcScreening svc, CancellationToken ct) =>
            Results.Ok(await svc.ResolveAsync(id, hitId, input, user.Subject(), ct)))
            .RequirePermission(Permissions.ApplicationsDecide);

        // Cross-country data requests (FR-FED-003..006).
        country.MapGet("/applications/{id:guid}/cross-border-requests", async (Guid id, SvcCrossBorder svc, CancellationToken ct) =>
            Results.Ok(await svc.ForApplicationAsync(id, ct)))
            .RequirePermission(Permissions.ApplicationsRead);
        country.MapPost("/applications/{id:guid}/cross-border-requests", async (Guid id, CrossBorderRequestInput input, ClaimsPrincipal user, SvcCrossBorder svc, CancellationToken ct) =>
            Results.Ok(await svc.RequestAsync(id, input, user.Subject(), ct)))
            .RequirePermission(Permissions.CrossBorderRequest);
        country.MapGet("/cross-border-requests/incoming", async (bool? openOnly, ClaimsPrincipal user, SvcCrossBorder svc, CancellationToken ct) =>
            Results.Ok(await svc.IncomingAsync(openOnly ?? true, user.Subject(), ct)))
            .RequirePermission(Permissions.CrossBorderDecide);
        country.MapPost("/cross-border-requests/{id:guid}/decide", async (Guid id, CrossBorderDecisionInput input, ClaimsPrincipal user, SvcCrossBorder svc, CancellationToken ct) =>
            Results.Ok(await svc.DecideAsync(id, input, user.Subject(), ct)))
            .RequirePermission(Permissions.CrossBorderDecide);

        // FR-PAY-008, 009: fee ledger by recipient and account code, and reconciliation with the payment provider.
        country.MapGet("/reports/settlement", async (DateTimeOffset? from, DateTimeOffset? to, SvcSettlement svc, CancellationToken ct) =>
            Results.Ok(await svc.BuildAsync(from, to, ct)))
            .RequirePermission(Permissions.ReportsRead);
        // ADR-032 A5: the operator's share for a period, signed by this node, for the country to settle with the operator.
        country.MapGet("/reports/settlement/platform-statement", async (DateTimeOffset? from, DateTimeOffset? to, SvcSettlement svc, FederationSigningKey key, Vnti.Contracts.Federation.MemberListPublisher publisher, TimeProvider time, CancellationToken ct) =>
        {
            var statement = PlatformStatement.Of(await svc.BuildAsync(from, to, ct), publisher.DeploymentId);
            var signed = Vnti.Contracts.Federation.SignedDocument.Sign(
                Vnti.Contracts.Federation.SignedDocument.PlatformStatementType, publisher.DeploymentId, JsonSerializer.SerializeToElement(statement, PlatformStatement.Json), time.GetUtcNow(), null, key.Credentials);
            return Results.Ok(new { statement, signed });
        }).RequirePermission(Permissions.ReportsRead);
        country.MapGet("/reports/operations", async (DateTimeOffset? from, DateTimeOffset? to, SvcNodeReports svc, CancellationToken ct) =>
            Results.Ok(await svc.BuildAsync(from, to, ct)))
            .RequirePermission(Permissions.ReportsRead);

        // ADR-028: home-country attestations for this country's citizens, and the country profile.
        country.MapGet("/home-attestations", async (bool? openOnly, ClaimsPrincipal user, SvcHomeAttestations svc, CancellationToken ct) =>
            Results.Ok(await svc.ListAsync(openOnly ?? true, user.Subject(), ct)))
            .RequirePermission(Permissions.HomeAttestationDecide);
        country.MapPost("/home-attestations/{id:guid}/issue", async (Guid id, HomeAttestationIssueInput input, ClaimsPrincipal user, SvcHomeAttestations svc, CancellationToken ct) =>
            Results.Ok(await svc.IssueAsync(id, input, user.Subject(), ct)))
            .RequirePermission(Permissions.HomeAttestationDecide);
        country.MapPost("/home-attestations/{id:guid}/refuse", async (Guid id, ReasonRequest input, ClaimsPrincipal user, SvcHomeAttestations svc, CancellationToken ct) =>
            Results.Ok(await svc.RefuseAsync(id, input.Reason, user.Subject(), ct)))
            .RequirePermission(Permissions.HomeAttestationDecide);
        country.MapPost("/home-attestations/{id:guid}/revoke", async (Guid id, ReasonRequest input, ClaimsPrincipal user, SvcHomeAttestations svc, CancellationToken ct) =>
            Results.Ok(await svc.RevokeAsync(id, input.Reason, user.Subject(), ct)))
            .RequirePermission(Permissions.HomeAttestationDecide);
        country.MapGet("/country-profile", (SvcCountryProfile svc) => Results.Ok(svc.Current()))
            .RequirePermission(Permissions.ApplicationsRead);
        country.MapPost("/country-profile/republish", async (SvcCountryProfile svc, CancellationToken ct) =>
        {
            await svc.PublishAsync(ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ProductsManage);
        country.MapPost("/applications/{id:guid}/employer-review", async (Guid id, ReasonRequest input, ClaimsPrincipal user, SvcAuthorisations svc, CancellationToken ct) =>
        {
            await svc.CompleteEmployerReviewAsync(id, input.Reason, user.Subject(), ct);
            return Results.NoContent();
        }).RequirePermission(Permissions.ApplicationsDecide);

        country.MapGet("/audit/head", async (ISvcAudit audit, CancellationToken ct) => Results.Ok(await audit.GetHeadAsync(ct)))
            .RequirePermission(Permissions.AuditRead);
        country.MapGet("/audit/verify", async (ISvcAudit audit, CancellationToken ct) => Results.Ok(await audit.VerifyAsync(ct)))
            .RequirePermission(Permissions.AuditRead);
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
