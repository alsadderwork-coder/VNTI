using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Vnti.Core.Domain.Audit;
using Vnti.Contracts.Federation;
using Vnti.Infra.Audit;
using Vnti.Infra.Messaging;

namespace Vnti.Api.Common.Federation;

/// <summary>The federation receive endpoint (ADR-023). Authentication is the envelope signature, not a bearer token.</summary>
public static class FederationEndpoints
{
    private const int MaxEnvelopeBytes = 1024 * 1024;

    public const string MembersPath = "/federation/v1/members";

    public static void MapFederationReceiver(this IEndpointRouteBuilder endpoints)
    {
        // ADR-032 B1: the member list this deployment trusts, for peers to pull and verify. Public data only.
        endpoints.MapGet(MembersPath, (MemberListPublisher publisher) =>
            Results.Text(publisher.Publish(), "application/jwt")).AllowAnonymous();

        // ADR-032 B3: which deployments are trusted now and which conflicting entries were seen.
        endpoints.MapGet(MembersPath + "/status", (TrustRegistry registry, MemberListPublisher publisher) => Results.Ok(new
        {
            deployment = publisher.DeploymentId,
            members = registry.Deployments(),
            conflicts = registry.Conflicts(),
        })).AllowAnonymous();

        endpoints.MapPost(HttpFederationTransport.Path, async (HttpContext http, EnvelopeVerifier verifier, MessageDispatcher dispatcher, SvcAudit audit, FederationMtls mtls, CancellationToken cancellationToken) =>
        {
            if (http.Request.ContentLength is > MaxEnvelopeBytes)
            {
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }

            using var reader = new StreamReader(http.Request.Body);
            var envelope = await reader.ReadToEndAsync(cancellationToken);
            var verification = await verifier.VerifyAsync(envelope.Trim());
            if (!verification.IsValid)
            {
                await audit.AppendAsync(
                    new AuditEntry("federation", "federation.envelope.rejected", AuditOutcomes.Denied, Reason: $"{verification.Rejection}: {verification.Detail}"),
                    cancellationToken);
                return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "envelope rejected", detail: verification.Rejection.ToString());
            }

            var verified = verification.Message!;
            if (mtls.Check(http.Connection.ClientCertificate, verified.Sender) is { } transportProblem)
            {
                await audit.AppendAsync(
                    new AuditEntry("federation", "federation.envelope.rejected", AuditOutcomes.Denied, Reason: $"mtls: {transportProblem}"),
                    cancellationToken);
                return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "client certificate rejected");
            }

            var result = await dispatcher.DispatchAsync(
                new IncomingMessage(verified.MessageId, verified.Sender, verified.Message.MessageType, verified.Message.Purpose, verified.Message.CorrelationId, verified.Message.Payload),
                cancellationToken);
            return result switch
            {
                DispatchResult.Applied or DispatchResult.AlreadyApplied => Results.Accepted(),
                DispatchResult.NoHandler => Results.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "unknown message type"),
                _ => Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: result.ToString()),
            };
        }).AllowAnonymous().DisableAntiforgery();
    }
}
