using System.Text.Json;

namespace Vnti.Core.Services.Messaging;

/// <summary>Result of checking an attestation from another deployment.</summary>
public sealed record AttestationCheck(bool IsValid, JsonElement? Body, string? Problem);

/// <summary>
/// Signs and checks answers to cross-country data requests with the deployment's federation key and
/// the trust bundle (ADR-023), end to end between the two nodes.
/// </summary>
public interface ISourceAttestations
{
    /// <summary>Signs <paramref name="body"/> for <paramref name="audience"/>; the request id becomes the token id.</summary>
    string Sign(string audience, Guid requestId, JsonElement body);

    /// <summary>Checks that <paramref name="attestation"/> was signed by <paramref name="issuer"/>, for this deployment, about this request.</summary>
    Task<AttestationCheck> VerifyAsync(string attestation, string issuer, Guid requestId);

}
