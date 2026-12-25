using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Vnti.Wallet.Core;

/// <summary>Evidence for one key: its Android attestation chain (base64 DER), or for a software key its JWK and a proof over the challenge.</summary>
public sealed record KeyEvidence(
    [property: JsonPropertyName("certificateChain")] IReadOnlyList<string>? CertificateChain,
    [property: JsonPropertyName("jwk")] JsonObject? Jwk,
    [property: JsonPropertyName("proof")] string? Proof);

public sealed record AttestationRequest(
    [property: JsonPropertyName("challenge")] string Challenge,
    [property: JsonPropertyName("instanceKey")] KeyEvidence InstanceKey,
    [property: JsonPropertyName("holderKeys")] IReadOnlyList<KeyEvidence> HolderKeys);

/// <summary>What the wallet provider returns: the client attestation for the instance key and a key attestation for the holder keys.</summary>
public sealed record Attestations(
    [property: JsonPropertyName("clientId")] string ClientId,
    [property: JsonPropertyName("clientAttestation")] string ClientAttestation,
    [property: JsonPropertyName("keyAttestation")] string? KeyAttestation,
    [property: JsonPropertyName("keyStorage")] string KeyStorage,
    [property: JsonPropertyName("expiresAt")] DateTimeOffset ExpiresAt);

/// <summary>The wallet provider backend (ADR-027 decision 7): challenges and attestations for this wallet instance.</summary>
public interface IWalletProvider
{
    Task<string> ChallengeAsync(CancellationToken ct);

    Task<Attestations> AttestAsync(AttestationRequest request, CancellationToken ct);
}

/// <summary>The VNTI Home as wallet provider. The address is read at each call: the traveller may sign in with another country without a restart.</summary>
public sealed class HomeWalletProvider(HttpClient http, Func<Uri> homeBaseUrl) : IWalletProvider
{
    public async Task<string> ChallengeAsync(CancellationToken ct)
    {
        using var response = await http.PostAsync(new Uri(homeBaseUrl(), "/wallet/provider/challenge"), null, ct);
        await EnsureAsync(response, ct);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(ct);
        return body?["challenge"]?.GetValue<string>() ?? throw new WalletException("server_error", "the wallet provider gave no challenge");
    }

    public async Task<Attestations> AttestAsync(AttestationRequest request, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(new Uri(homeBaseUrl(), "/wallet/provider/attestations"), request, ct);
        await EnsureAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<Attestations>(ct) ?? throw new WalletException("server_error", "the wallet provider gave no attestation");
    }

    private static async Task EnsureAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(ct);
            throw new WalletException("wallet_provider_refused", $"the wallet provider returned {(int)response.StatusCode}: {(detail.Length > 300 ? detail[..300] : detail)}");
        }
    }
}
