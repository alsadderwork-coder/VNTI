using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Federation;

/// <summary>Signs outgoing federation messages with this deployment's own key (never a shared gateway key).</summary>
public sealed class EnvelopeSigner(string deploymentId, SigningCredentials credentials, TimeProvider timeProvider)
{
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    /// <param name="messageId">
    /// Stable id of the logical message (the outbox row id). A retry re-signs with the same id, so the
    /// receiver's durable inbox recognises it. Omitted, a new id is generated.
    /// </param>
    public string Sign(string recipient, FederationMessage message, TimeSpan? lifetime = null, string? messageId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipient);
        ArgumentNullException.ThrowIfNull(message);
        var effectiveLifetime = lifetime ?? TimeSpan.FromMinutes(2);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return _handler.CreateToken(new SecurityTokenDescriptor
        {
            TokenType = FederationProtocol.EnvelopeType,
            Issuer = deploymentId,
            Audience = recipient,
            IssuedAt = now,
            NotBefore = now,
            Expires = now + effectiveLifetime,
            SigningCredentials = credentials,
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Jti] = messageId ?? Guid.CreateVersion7().ToString("N"),
                [FederationProtocol.Claims.ProtocolVersion] = FederationProtocol.Version,
                [FederationProtocol.Claims.MessageType] = message.MessageType,
                [FederationProtocol.Claims.Purpose] = message.Purpose,
                [FederationProtocol.Claims.CorrelationId] = message.CorrelationId,
                [FederationProtocol.Claims.Payload] = message.Payload.Clone(),
            },
        });
    }

    public static JsonElement ToPayload<T>(T value) => JsonSerializer.SerializeToElement(value);
}
