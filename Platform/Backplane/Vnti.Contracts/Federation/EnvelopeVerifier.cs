using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Vnti.Contracts.Federation;

/// <summary>
/// Verifies incoming federation envelopes inside the receiving process: sender keys come only from
/// the trust registry, the recipient must be this deployment, lifetime is bounded, and each message
/// id is accepted once (replay protection).
/// </summary>
public sealed class EnvelopeVerifier(string selfDeploymentId, TrustRegistry registry, IReplayCache replayCache, TimeProvider timeProvider)
{
    // The library's default limit (250 KB) refuses an application that carries documents.
    private readonly JsonWebTokenHandler _handler = new() { MaximumTokenSizeInBytes = FederationProtocol.MaxEnvelopeBytes };

    public async Task<EnvelopeVerificationResult> VerifyAsync(string envelope)
    {
        JsonWebToken unverified;
        try
        {
            unverified = new JsonWebToken(envelope);
        }
        catch (ArgumentException)
        {
            return Reject(EnvelopeRejection.Malformed, "not a compact JWS");
        }

        var sender = unverified.Issuer;
        var senderKeys = registry.KeysFor(sender);
        if (senderKeys.Count == 0)
        {
            return Reject(EnvelopeRejection.UnknownSender, $"no trusted keys for '{sender}'");
        }

        var result = await _handler.ValidateTokenAsync(envelope, new TokenValidationParameters
        {
            ValidIssuer = sender,
            ValidAudience = selfDeploymentId,
            ValidTypes = [FederationProtocol.EnvelopeType],
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.EcdsaSha256],
            IssuerSigningKeys = senderKeys,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ClockSkew = FederationProtocol.ClockSkew,
            LifetimeValidator = (notBefore, expires, _, _) =>
            {
                var now = timeProvider.GetUtcNow().UtcDateTime;
                return expires is not null
                    && now <= expires.Value + FederationProtocol.ClockSkew
                    && (notBefore is null || now + FederationProtocol.ClockSkew >= notBefore.Value);
            },
        });

        if (!result.IsValid)
        {
            return result.Exception switch
            {
                SecurityTokenInvalidAudienceException => Reject(EnvelopeRejection.WrongRecipient, $"addressed to '{unverified.Audiences.FirstOrDefault()}'"),
                SecurityTokenInvalidLifetimeException or SecurityTokenExpiredException => Reject(EnvelopeRejection.Expired, "outside its lifetime"),
                _ => Reject(EnvelopeRejection.BadSignature, result.Exception?.GetType().Name),
            };
        }

        if (unverified.ValidTo - unverified.ValidFrom > FederationProtocol.MaxEnvelopeLifetime)
        {
            return Reject(EnvelopeRejection.LifetimeTooLong, "lifetime exceeds the protocol maximum");
        }

        if (!unverified.TryGetPayloadValue<int>(FederationProtocol.Claims.ProtocolVersion, out var version) || version != FederationProtocol.Version)
        {
            return Reject(EnvelopeRejection.UnsupportedVersion, $"protocol version {version}");
        }

        if (!unverified.TryGetPayloadValue<string>(FederationProtocol.Claims.MessageType, out var messageType)
            || !unverified.TryGetPayloadValue<string>(FederationProtocol.Claims.Purpose, out var purpose)
            || !unverified.TryGetPayloadValue<string>(FederationProtocol.Claims.CorrelationId, out var correlationId)
            || !unverified.TryGetPayloadValue<JsonElement>(FederationProtocol.Claims.Payload, out var payload)
            || string.IsNullOrEmpty(unverified.Id))
        {
            return Reject(EnvelopeRejection.Malformed, "missing envelope fields");
        }

        // Registered last, so a rejected envelope cannot block a later valid one with the same id.
        var expiresAt = new DateTimeOffset(unverified.ValidTo, TimeSpan.Zero) + FederationProtocol.ClockSkew;
        if (!replayCache.TryRegister($"{sender}|{unverified.Id}", expiresAt))
        {
            return Reject(EnvelopeRejection.Replayed, $"message {unverified.Id} already accepted");
        }

        return new EnvelopeVerificationResult(
            new VerifiedFederationMessage(
                unverified.Id,
                sender,
                selfDeploymentId,
                new DateTimeOffset(unverified.IssuedAt, TimeSpan.Zero),
                new FederationMessage(messageType, purpose, correlationId, payload.Clone())),
            EnvelopeRejection.None,
            null);
    }

    private static EnvelopeVerificationResult Reject(EnvelopeRejection rejection, string? detail) => new(null, rejection, detail);
}
