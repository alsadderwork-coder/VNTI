using System.Text.Json;

namespace Vnti.Contracts.Federation;

/// <summary>A message to send: type, purpose and correlation travel in the signed envelope with the payload.</summary>
public sealed record FederationMessage(string MessageType, string Purpose, string CorrelationId, JsonElement Payload);

/// <summary>A message whose signature, sender, recipient, lifetime and uniqueness have been verified.</summary>
public sealed record VerifiedFederationMessage(
    string MessageId,
    string Sender,
    string Recipient,
    DateTimeOffset IssuedAt,
    FederationMessage Message);

public enum EnvelopeRejection
{
    None,
    Malformed,
    UnknownSender,
    BadSignature,
    WrongRecipient,
    Expired,
    LifetimeTooLong,
    UnsupportedVersion,
    Replayed,
}

public sealed record EnvelopeVerificationResult(VerifiedFederationMessage? Message, EnvelopeRejection Rejection, string? Detail)
{
    public bool IsValid => Message is not null;
}
