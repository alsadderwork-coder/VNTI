using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vnti.Contracts.Credentials;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Raw OpenID4VCI calls as a third-party wallet makes them (ADR-027): DPoP proofs with the server nonce on the
/// token and credential endpoints, and the transaction code the traveller receives by e-mail.
/// </summary>
internal static class WalletProtocol
{
    public static (string Issuer, string Code) ReadOffer(string offerUri)
    {
        var json = Uri.UnescapeDataString(offerUri[(offerUri.IndexOf("credential_offer=", StringComparison.Ordinal) + "credential_offer=".Length)..]);
        var offer = JsonNode.Parse(json)!;
        return (offer["credential_issuer"]!.GetValue<string>(), offer["grants"]![CredentialProtocol.PreAuthorizedCodeGrant]!["pre-authorized_code"]!.GetValue<string>());
    }

    /// <summary>Asks the home service to e-mail the offer's transaction code and reads it from the simulated mailbox.</summary>
    public static async Task<string> TxCodeAsync(HttpClient home, HttpClient sim, string email, Guid draftId, CancellationToken ct)
    {
        static IEnumerable<string> Codes(JsonElement mail) => mail.EnumerateArray().Select(m => m.GetProperty("body").GetString()!).Where(b => b.Contains("to your wallet is", StringComparison.Ordinal));
        var before = Codes(await sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct)).ToList();
        (await home.PostAsync($"/api/traveller/applications/{draftId}/wallet-code", null, ct)).EnsureSuccessStatusCode();
        var mail = await PilotStack.WaitForAsync(() => sim.GetFromJsonAsync<JsonElement>($"/notifications/v1/messages?to={Uri.EscapeDataString(email)}", ct), m => Codes(m).Count() > before.Count, "wallet code e-mail");

        // The mailbox order is not guaranteed: take the message that was not there before.
        var body = Codes(mail).Except(before).Single();
        return body.Split(' ', '.').First(w => w.Length == 6 && w.All(char.IsAsciiDigit));
    }

    public static Task<(HttpStatusCode Status, JsonElement Body)> TokenAsync(HttpClient node, string issuer, string code, string? txCode, ECDsa dpop, CancellationToken ct)
    {
        var form = new Dictionary<string, string> { ["grant_type"] = CredentialProtocol.PreAuthorizedCodeGrant, ["pre-authorized_code"] = code };
        if (txCode is not null)
        {
            form["tx_code"] = txCode;
        }

        return DpopPostAsync(node, issuer + "/oid4vci/token", () => new FormUrlEncodedContent(form), dpop, null, ct);
    }

    public static async Task<(HttpStatusCode Status, JsonElement Body)> IssueAsync(HttpClient node, string issuer, string accessToken, ECDsa dpop, ECDsa holder, string audience, CancellationToken ct, string? keyAttestation = null)
    {
        var nonce = (await (await node.PostAsync("/oid4vci/nonce", null, ct)).Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("c_nonce").GetString()!;
        var proof = Holder.CreateProof(holder, audience, nonce, DateTimeOffset.UtcNow, keyAttestation);
        return await DpopPostAsync(node, issuer + "/oid4vci/credential", () => JsonContent.Create(new { credential_configuration_id = "vnti_destination_authorisation", proofs = new { jwt = new[] { proof } } }), dpop, accessToken, ct);
    }

    /// <summary>Sends with a DPoP proof; on use_dpop_nonce, once more with the nonce the server returned.</summary>
    public static async Task<(HttpStatusCode Status, JsonElement Body)> DpopPostAsync(HttpClient node, string uri, Func<HttpContent> content, ECDsa dpop, string? accessToken, CancellationToken ct, string? nonce = null)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(uri).PathAndQuery) { Content = content() };
            request.Headers.Add(Dpop.Header, Dpop.CreateProof(dpop, "POST", uri, DateTimeOffset.UtcNow, accessToken, nonce));
            if (accessToken is not null)
            {
                request.Headers.Authorization = new(Dpop.TokenType, accessToken);
            }

            using var response = await node.SendAsync(request, ct);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (attempt == 0 && body.TryGetProperty("error", out var error) && error.GetString() == Dpop.UseNonceError)
            {
                nonce = response.Headers.GetValues(Dpop.NonceHeader).Single();
                continue;
            }

            return (response.StatusCode, body);
        }
    }
}
