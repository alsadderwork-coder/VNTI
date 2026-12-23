using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common.Federation;
using Vnti.Api.Common.Mvc;
using Vnti.Contracts.Federation;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.Messaging;
using Vnti.Infra.Services.Audit;

namespace Vnti.Api.Common.Controllers;

[ApiController]
[VntiDeployment(VntiHost.Integration, StoreKind.Home)]
[VntiDeployment(VntiHost.Integration, StoreKind.Node)]
public sealed class FederationController : ControllerBase
{
    // ADR-032 B1: the member list this deployment trusts, for peers to pull and verify. Public data only.
    [HttpGet(MembersPath)]
    [AllowAnonymous]
    public IResult GetMemberList([FromServices] MemberListPublisher publisher) =>
        Results.Text(publisher.Publish(), "application/jwt");

    // ADR-032 B3: which deployments are trusted now and which conflicting entries were seen.
    [HttpGet(MembersPath + "/status")]
    [AllowAnonymous]
    public IResult GetMemberListStatus([FromServices] TrustRegistry registry, [FromServices] MemberListPublisher publisher) =>
        Results.Ok(new
        {
            deployment = publisher.DeploymentId,
            members = registry.Deployments(),
            conflicts = registry.Conflicts(),
        });

    [HttpPost(HttpFederationTransport.Path)]
    [RequestSizeLimit(FederationProtocol.MaxEnvelopeBytes)]
    [AllowAnonymous]
    public async Task<IResult> ReceiveEnvelope([FromServices] EnvelopeVerifier verifier, [FromServices] MessageDispatcher dispatcher, [FromServices] SvcAudit audit, [FromServices] FederationMtls mtls, [FromServices] CountryGrantCheck grants, CancellationToken cancellationToken)
    {
        var http = HttpContext;
        if (http.Request.ContentLength is > FederationProtocol.MaxEnvelopeBytes)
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

        // ADR-047: what this country granted the sender's country. The sender is proven by now, so it is told the reason.
        if (await grants.RefusalAsync(http, verified.Sender, verified.Message.MessageType, cancellationToken) is { } refusal)
        {
            await audit.AppendAsync(
                new AuditEntry(verified.Sender, "federation.grant.refused", AuditOutcomes.Denied, TargetType: verified.Message.MessageType, TargetId: verified.MessageId,
                    Reason: $"{refusal.Reason} (from {CountryGrantCheck.AddressOf(http.Connection.RemoteIpAddress)})", Purpose: verified.Message.Purpose, CorrelationId: verified.Message.CorrelationId),
                cancellationToken);
            return Results.Problem(statusCode: refusal.StatusCode, title: "grant refused", detail: refusal.Reason);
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
    }

    public const string MembersPath = "/federation/v1/members";
}
