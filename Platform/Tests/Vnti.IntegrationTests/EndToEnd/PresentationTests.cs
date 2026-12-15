using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Vnti.Credentials;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// OpenID4VP 1.0 (ADR-026, FR-CRE-007/008/011): a registered verifier asks the destination node for a
/// presentation request, the wallet answers it with direct_post, and the verifier reads an outcome limited
/// to its claim set. A state answers once; a presentation bound to another nonce is refused.
/// </summary>
public sealed class PresentationTests(PostgresFixture postgres)
{
    [Fact]
    public async Task A_border_verifier_receives_a_wallet_presentation_limited_to_its_claim_set()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var hub = stack.Client("hub");
        var sim = stack.Client("simulators");
        var ae = stack.Client("AE");
        await PilotStack.WaitForAsync(() => hub.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        var email = $"vp-{Guid.NewGuid():N}@example.test";
        PilotStack.UseToken(hub, await TravellerFlow.RegisterAndSignInAsync(hub, sim, email, ct));
        var passport = $"VP{Random.Shared.Next(1000000, 9999999)}";
        await TravellerFlow.ActivateProfileAsync(hub, "Rana", $"Present{Guid.NewGuid():N}"[..12], passport, ct);
        await TravellerFlow.ApplyAndPayAsync(hub, sim, ["AE"], ct);
        var draft = (await PilotStack.WaitForAsync(() => TravellerFlow.WaitForStatusAsync(hub, "AE", "Granted", ct), d => d.Single().TryGetProperty("walletOffer", out var o) && o.ValueKind == JsonValueKind.String, "wallet offer")).Single();
        var (issuer, code) = WalletProtocol.ReadOffer(draft.GetProperty("walletOffer").GetString()!);
        using var dpop = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var txCode = await WalletProtocol.TxCodeAsync(hub, sim, email, draft.GetProperty("id").GetGuid(), ct);
        var accessToken = (await WalletProtocol.TokenAsync(ae, issuer, code, txCode, dpop, ct)).Body.GetProperty("access_token").GetString()!;
        using var holder = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var sdJwt = (await WalletProtocol.IssueAsync(ae, issuer, accessToken, dpop, holder, issuer, ct)).Body.GetProperty("credentials")[0].GetProperty("credential").GetString()!;

        var border = stack.Secrets.Verifiers.Single(v => v.Country == "AE" && v.ClaimSet == "border");
        var carrier = stack.Secrets.Verifiers.Single(v => v.Country == "AE" && v.ClaimSet == "carrier");
        var borderClient = await VerifierAsync(stack, border.ClientId, border.PrivateKeyPath, issuer, ct);
        var carrierClient = await VerifierAsync(stack, carrier.ClientId, carrier.PrivateKeyPath, issuer, ct);

        // Border: the request asks for names and document, the wallet presents everything it holds.
        var start = await (await borderClient.PostAsync("/api/countries/AE/presentations", null, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        var request = Openid4Vp.ParseAuthorizationRequest(start.GetProperty("authorizationRequest").GetString()!);
        Assert.Contains("family_name", request.RequestedClaims);
        Assert.Equal(issuer + "/oid4vp/response", request.ResponseUri);
        var presentation = Holder.Present(sdJwt, Holder.DisclosableClaims(sdJwt), holder, request.ClientId, request.Nonce, DateTimeOffset.UtcNow);
        var accepted = await PostResponseAsync(ae, request.State, Openid4Vp.VpToken(request.CredentialQueryId, presentation), ct);
        Assert.True(accepted.IsSuccessStatusCode, await accepted.Content.ReadAsStringAsync(ct));
        var outcome = await borderClient.GetFromJsonAsync<JsonElement>($"/api/countries/AE/presentations/{start.GetProperty("id").GetGuid()}", ct);
        Assert.Equal("completed", outcome.GetProperty("status").GetString());
        Assert.Equal("authorised", outcome.GetProperty("result").GetString());
        Assert.Equal("AE", outcome.GetProperty("destination").GetString());
        Assert.Equal(passport, outcome.GetProperty("claims").GetProperty("document_number").GetString());

        // The same state cannot be answered twice.
        var replay = await PostResponseAsync(ae, request.State, Openid4Vp.VpToken(request.CredentialQueryId, presentation), ct);
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);

        // Carrier: no personal claims requested, and claims the wallet over-shares are dropped.
        var carrierStart = await (await carrierClient.PostAsync("/api/countries/AE/presentations", null, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        var carrierRequest = Openid4Vp.ParseAuthorizationRequest(carrierStart.GetProperty("authorizationRequest").GetString()!);
        Assert.Empty(carrierRequest.RequestedClaims);
        var overShared = Holder.Present(sdJwt, Holder.DisclosableClaims(sdJwt), holder, carrierRequest.ClientId, carrierRequest.Nonce, DateTimeOffset.UtcNow);
        (await PostResponseAsync(ae, carrierRequest.State, Openid4Vp.VpToken(carrierRequest.CredentialQueryId, overShared), ct)).EnsureSuccessStatusCode();
        var carrierOutcome = await carrierClient.GetFromJsonAsync<JsonElement>($"/api/countries/AE/presentations/{carrierStart.GetProperty("id").GetGuid()}", ct);
        Assert.Equal("authorised", carrierOutcome.GetProperty("result").GetString());
        Assert.Empty(carrierOutcome.GetProperty("claims").EnumerateObject());

        // Another verifier cannot read the border outcome.
        Assert.Equal(HttpStatusCode.NotFound, (await carrierClient.GetAsync($"/api/countries/AE/presentations/{start.GetProperty("id").GetGuid()}", ct)).StatusCode);

        // A presentation bound to another nonce is refused and uses up the request.
        var third = await (await borderClient.PostAsync("/api/countries/AE/presentations", null, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        var thirdRequest = Openid4Vp.ParseAuthorizationRequest(third.GetProperty("authorizationRequest").GetString()!);
        var wrongNonce = Holder.Present(sdJwt, ["given_name"], holder, thirdRequest.ClientId, "another-nonce", DateTimeOffset.UtcNow);
        var refused = await PostResponseAsync(ae, thirdRequest.State, Openid4Vp.VpToken(thirdRequest.CredentialQueryId, wrongNonce), ct);
        Assert.Equal("invalid_presentation", (await refused.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("error").GetString());
        var failed = await borderClient.GetFromJsonAsync<JsonElement>($"/api/countries/AE/presentations/{third.GetProperty("id").GetGuid()}", ct);
        Assert.Equal("failed", failed.GetProperty("status").GetString());

        // The traveller's disclosure log shows the carrier presentation (field names only); AE withholds border
        // entries under its law in the pilot stack, so the border presentation does not appear.
        await PilotStack.WaitForAsync(() => hub.GetFromJsonAsync<JsonElement>("/api/traveller/disclosures", ct), d => d.EnumerateArray().Count(e => e.GetProperty("purpose").GetString() == "verification:carrier") == 1, "carrier presentation in disclosure log");
        Assert.DoesNotContain(passport, await hub.GetStringAsync("/api/traveller/disclosures", ct), StringComparison.Ordinal);
    }

    private static Task<HttpResponseMessage> PostResponseAsync(HttpClient node, string state, string vpToken, CancellationToken ct) =>
        node.PostAsync("/oid4vp/response", new FormUrlEncodedContent(new Dictionary<string, string> { ["state"] = state, ["vp_token"] = vpToken }), ct);

    internal static async Task<HttpClient> VerifierAsync(PilotStack stack, string clientId, string keyPath, string nodeBase, CancellationToken ct)
    {
        var client = stack.Client("AE");
        using var rsa = RSA.Create();
        rsa.ImportFromPem(await File.ReadAllTextAsync(keyPath, ct));
        var now = DateTime.UtcNow;
        var assertion = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = clientId,
            Audience = nodeBase + "/verification/v1/token",
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(2),
            Claims = new Dictionary<string, object> { ["sub"] = clientId, ["jti"] = Guid.NewGuid().ToString("N") },
            SigningCredentials = new SigningCredentials(new RsaSecurityKey(rsa.ExportParameters(true)), SecurityAlgorithms.RsaSha256),
        });
        var response = await client.PostAsync("/verification/v1/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_assertion_type"] = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer",
            ["client_assertion"] = assertion,
        }), ct);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.True(response.IsSuccessStatusCode, body.GetRawText());
        PilotStack.UseToken(client, body.GetProperty("access_token").GetString()!);
        return client;
    }
}
