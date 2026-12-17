using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vnti.Api.Common;
using Vnti.Api.Common.Federation;
using Vnti.Api.Common.Mvc;
using Vnti.Contracts.Federation;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Messaging;
using Vnti.Infra.Services.Audit;

namespace Vnti.Api.Integration.Controllers;

/// <summary>
/// ADR-047: gives this country's own traveller service the current grant token of another member, so the credential and
/// its one-time codes stay in the node. The request is a signed envelope; only this country's traveller service may send it.
/// </summary>
[ApiController]
[VntiDeployment(VntiHost.Integration, StoreKind.Node)]
public sealed class PeerTokenController : ControllerBase
{
    [HttpPost(HomeGrantTokenSource.Path)]
    [AllowAnonymous]
    [RequestSizeLimit(64 * 1024)]
    public async Task<IResult> Token([FromServices] EnvelopeVerifier verifier, [FromServices] FederationMtls mtls, [FromServices] OwnCountry own, [FromServices] IGrantTokenSource tokens, [FromServices] SvcAudit audit, CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body);
        var verification = await verifier.VerifyAsync((await reader.ReadToEndAsync(ct)).Trim());
        var message = verification.Message;
        var refusal = message is null ? $"{verification.Rejection}: {verification.Detail}"
            : mtls.Check(HttpContext.Connection.ClientCertificate, message.Sender) is { } transport ? $"mtls: {transport}"
            : message.Sender != Deployments.Home(own.Code) ? $"{message.Sender} may not ask for tokens here"
            : message.Message.MessageType != MessageTypes.PeerTokenRequest || message.Message.Purpose != MessagePurposes.CountryAccess ? "not a token request"
            : null;
        if (refusal is not null)
        {
            await audit.AppendAsync(new AuditEntry(message?.Sender ?? "federation", "federation.peer-token.refused", AuditOutcomes.Denied, Reason: $"{refusal} (from {CountryGrantCheck.AddressOf(HttpContext.Connection.RemoteIpAddress)})"), ct);
            return Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "token request refused");
        }

        var request = new IncomingMessage(message!.MessageId, message.Sender, message.Message.MessageType, message.Message.Purpose, message.Message.CorrelationId, message.Message.Payload).Read<PeerTokenRequestV1>();
        var token = await tokens.TokenAsync(request.Country, request.RejectedToken, ct);
        return Results.Json(new PeerTokenV1(token.Token, token.ExpiresAt, token.Problem), Outbox.JsonOptions);
    }
}
