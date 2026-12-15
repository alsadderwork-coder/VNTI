using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.Tokens;
using Vnti.Credentials;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// Wallet issuance (ADR-026, FR-CRE-008/009/011): the destination node issues an SD-JWT VC over the
/// OpenID4VCI 1.0 pre-authorised code flow; the holder presents only some claims; a verifier checks the
/// presentation and the signed Token Status List, which follows suspension and reinstatement.
/// </summary>
public sealed class WalletIssuanceTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Destination_issues_to_a_wallet_and_status_list_follows_the_authorisation()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var hub = stack.Client("hub");
        var sim = stack.Client("simulators");
        var ae = stack.Client("AE");
        await PilotStack.WaitForAsync(() => hub.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(hub, await TravellerFlow.RegisterAndSignInAsync(hub, sim, $"wallet-{Guid.NewGuid():N}@example.test", ct));
        var passport = $"WL{Random.Shared.Next(1000000, 9999999)}";
        await TravellerFlow.ActivateProfileAsync(hub, "Lina", $"Wallet{Guid.NewGuid():N}"[..12], passport, ct);
        await TravellerFlow.ApplyAndPayAsync(hub, sim, ["AE"], ct);
        var draft = (await PilotStack.WaitForAsync(() => TravellerFlow.WaitForStatusAsync(hub, "AE", "Granted", ct), d => d.Single().TryGetProperty("walletOffer", out var o) && o.ValueKind == JsonValueKind.String, "wallet offer")).Single();

        // The offer: openid-credential-offer://?credential_offer=<json> with a pre-authorised code.
        var offerUri = draft.GetProperty("walletOffer").GetString()!;
        Assert.StartsWith(CredentialProtocol.CredentialOfferScheme, offerUri);
        var (issuer, code) = ReadOffer(offerUri);
        var metadata = await ae.GetFromJsonAsync<JsonElement>("/.well-known/openid-credential-issuer", ct);
        Assert.Equal(issuer, metadata.GetProperty("credential_issuer").GetString());
        Assert.Equal("dc+sd-jwt", metadata.GetProperty("credential_configurations_supported").GetProperty("vnti_destination_authorisation").GetProperty("format").GetString());
        var asMetadata = await ae.GetFromJsonAsync<JsonElement>("/.well-known/oauth-authorization-server", ct);
        Assert.True(asMetadata.GetProperty("pre-authorized_grant_anonymous_access_supported").GetBoolean());

        // Token: single use.
        var accessToken = (await Token(ae, code, ct)).GetProperty("access_token").GetString()!;
        var reused = await Token(ae, code, ct);
        Assert.Equal("invalid_grant", reused.GetProperty("error").GetString());

        using var holder = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var credential = await IssueAsync(ae, accessToken, holder, issuer, ct);
        Assert.True(credential.Status == HttpStatusCode.OK, credential.Body.GetRawText());
        var sdJwt = credential.Body.GetProperty("credentials")[0].GetProperty("credential").GetString()!;
        Assert.Contains("authorisation_number", Holder.DisclosableClaims(sdJwt));
        Assert.DoesNotContain(passport, SdJwtParts.Parse(sdJwt).IssuerJwt.Split('.').Select(p => p.Length % 4 == 1 ? string.Empty : Base64UrlEncoder.Decode(p)).Aggregate(string.Concat), StringComparison.Ordinal);

        // The access token cannot issue a second credential; a nonce cannot be replayed.
        Assert.Equal(HttpStatusCode.Unauthorized, (await IssueAsync(ae, accessToken, holder, issuer, ct)).Status);

        // After issuing, the traveller gets a fresh offer for another device.
        var refreshed = (await PilotStack.WaitForAsync(() => TravellerFlow.WaitForStatusAsync(hub, "AE", "Granted", ct), d => d.Single().GetProperty("walletOffer").GetString() != offerUri, "fresh wallet offer")).Single();
        var secondCode = ReadOffer(refreshed.GetProperty("walletOffer").GetString()!).Code;

        // A border verifier receives the authorisation number only, bound to its nonce.
        var presentation = Holder.Present(sdJwt, ["authorisation_number"], holder, "ae-border-verifier", "v-nonce-1", DateTimeOffset.UtcNow);
        // ADR-027: the credential and the status list are ES256 under the AE credential CA, carried in x5c.
        var keys = IssuerTrust.FromRoots(stack.CredentialRoots("AE"));
        var verified = await CredentialVerifier.VerifyPresentationAsync(presentation, keys, issuer, CredentialProtocol.AuthorisationVct, "ae-border-verifier", "v-nonce-1", DateTimeOffset.UtcNow);
        Assert.Equal(["authorisation_number"], verified.Disclosed.Keys);
        Assert.Equal("AE", verified.Visible["destination"]!.GetValue<string>());
        Assert.DoesNotContain(passport, presentation.Split('~').Skip(1).Select(d => d.Length == 0 || d.Contains('.') ? string.Empty : Base64UrlEncoder.Decode(d)).Aggregate(string.Concat), StringComparison.Ordinal);
        var status = verified.Status!;
        Assert.Equal(issuer + "/statuslists/1", status.Uri);
        Assert.Equal(TokenStatus.Valid, (await StatusAsync(ae, keys, status, ct)).StatusOf(status.Index));

        // The destination suspends: the status list says so, the traveller's offer is withdrawn.
        var supervisor = await TravellerFlow.SignedInAsync(stack, "AE", "supervisor@ae.vnti.test");
        var number = verified.Disclosed["authorisation_number"]!.GetValue<string>();
        var authorisationId = (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/AE/authorisations", ct)).EnumerateArray().Single(a => a.GetProperty("authorisationNumber").GetString() == number).GetProperty("id").GetGuid();
        (await supervisor.PostAsJsonAsync($"/api/countries/AE/authorisations/{authorisationId}/status", new { status = "Suspended", reason = "Synthetic check pending" }, ct)).EnsureSuccessStatusCode();
        var snapshot = await StatusAsync(ae, keys, status, ct);
        Assert.Equal(TokenStatus.Suspended, snapshot.StatusOf(status.Index));
        Assert.False(snapshot.IsExpired(DateTimeOffset.UtcNow.AddHours(23)));
        Assert.True(snapshot.IsExpired(DateTimeOffset.UtcNow.AddHours(25)));
        Assert.Equal("invalid_grant", (await Token(ae, secondCode, ct)).GetProperty("error").GetString());
        await PilotStack.WaitForAsync(() => hub.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct), d => d[0].GetProperty("walletOffer").ValueKind == JsonValueKind.Null, "offer withdrawn at hub");

        // Reinstated: valid again, and a new offer reaches the traveller.
        (await supervisor.PostAsJsonAsync($"/api/countries/AE/authorisations/{authorisationId}/status", new { status = "Active", reason = "Check completed" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(TokenStatus.Valid, (await StatusAsync(ae, keys, status, ct)).StatusOf(status.Index));
        await PilotStack.WaitForAsync(() => hub.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct), d => d[0].GetProperty("walletOffer").ValueKind == JsonValueKind.String, "offer after reinstatement");

        // Wrong proof audience is refused with the protocol error.
        var token2 = (await Token(ae, ReadOffer((await hub.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct))[0].GetProperty("walletOffer").GetString()!).Code, ct)).GetProperty("access_token").GetString()!;
        var wrongAudience = await IssueAsync(ae, token2, holder, "https://elsewhere.example", ct);
        Assert.Equal("invalid_proof", wrongAudience.Body.GetProperty("error").GetString());
    }

    internal static (string Issuer, string Code) ReadOffer(string offerUri)
    {
        var json = Uri.UnescapeDataString(offerUri[(offerUri.IndexOf("credential_offer=", StringComparison.Ordinal) + "credential_offer=".Length)..]);
        var offer = JsonNode.Parse(json)!;
        return (offer["credential_issuer"]!.GetValue<string>(), offer["grants"]![CredentialProtocol.PreAuthorizedCodeGrant]!["pre-authorized_code"]!.GetValue<string>());
    }

    internal static async Task<JsonElement> Token(HttpClient node, string code, CancellationToken ct)
    {
        var response = await node.PostAsync("/oid4vci/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = CredentialProtocol.PreAuthorizedCodeGrant,
            ["pre-authorized_code"] = code,
        }), ct);
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    internal static async Task<(HttpStatusCode Status, JsonElement Body)> IssueAsync(HttpClient node, string accessToken, ECDsa holder, string audience, CancellationToken ct)
    {
        var nonce = (await (await node.PostAsync("/oid4vci/nonce", null, ct)).Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("c_nonce").GetString()!;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/oid4vci/credential")
        {
            Content = JsonContent.Create(new { credential_configuration_id = "vnti_destination_authorisation", proofs = new { jwt = new[] { Holder.CreateProof(holder, audience, nonce, DateTimeOffset.UtcNow) } } }),
        };
        request.Headers.Authorization = new("Bearer", accessToken);
        var response = await node.SendAsync(request, ct);
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>(ct));
    }

    private static async Task<StatusListSnapshot> StatusAsync(HttpClient node, IssuerTrust keys, StatusReference status, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(status.Uri).PathAndQuery);
        request.Headers.Accept.ParseAdd(CredentialProtocol.StatusListMediaType);
        var response = await node.SendAsync(request, ct);
        Assert.Equal(CredentialProtocol.StatusListMediaType, response.Content.Headers.ContentType?.MediaType);
        return await StatusListToken.ReadAsync(await response.Content.ReadAsStringAsync(ct), keys, status.Uri, DateTimeOffset.UtcNow, "http://node-ae");
    }
}
