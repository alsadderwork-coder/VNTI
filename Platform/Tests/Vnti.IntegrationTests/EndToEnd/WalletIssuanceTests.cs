using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using Vnti.Contracts.Credentials;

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
        var home = stack.Client("home-tt"); // ADR-051: a visitor applying to TT is hosted by TT
        var sim = stack.Client("simulators");
        var tt = stack.Client("TT");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        var email = $"wallet-{Guid.NewGuid():N}@example.test";
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, email, ct));
        var passport = $"WL{Random.Shared.Next(1000000, 9999999)}";
        await TravellerFlow.ActivateProfileAsync(home, "Lina", $"Wallet{Guid.NewGuid():N}"[..12], passport, ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct);
        var draft = (await PilotStack.WaitForAsync(() => TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct), d => d.Single().TryGetProperty("walletOffer", out var o) && o.ValueKind == JsonValueKind.String, "wallet offer")).Single();

        // The offer: openid-credential-offer://?credential_offer=<json> with a pre-authorised code.
        var offerUri = draft.GetProperty("walletOffer").GetString()!;
        Assert.StartsWith(CredentialProtocol.CredentialOfferScheme, offerUri);
        var (issuer, code) = WalletProtocol.ReadOffer(offerUri);
        var metadata = await tt.GetFromJsonAsync<JsonElement>("/.well-known/openid-credential-issuer", ct);
        Assert.Equal(issuer, metadata.GetProperty("credential_issuer").GetString());
        Assert.Equal("dc+sd-jwt", metadata.GetProperty("credential_configurations_supported").GetProperty("vnti_destination_authorisation").GetProperty("format").GetString());
        var asMetadata = await tt.GetFromJsonAsync<JsonElement>("/.well-known/oauth-authorization-server", ct);
        Assert.True(asMetadata.GetProperty("pre-authorized_grant_anonymous_access_supported").GetBoolean());
        Assert.Equal("ES256", asMetadata.GetProperty("dpop_signing_alg_values_supported")[0].GetString());
        Assert.True(asMetadata.GetProperty("require_pushed_authorization_requests").GetBoolean());

        // ADR-027: the offer needs the transaction code the traveller receives by e-mail, and a DPoP proof with the server nonce.
        using var dpop = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var noProof = await tt.PostAsync("/oid4vci/token", new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = CredentialProtocol.PreAuthorizedCodeGrant, ["pre-authorized_code"] = code }), ct);
        Assert.Equal("invalid_dpop_proof", (await noProof.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("error").GetString());
        var wrongCode = await WalletProtocol.TokenAsync(tt, issuer, code, "000000", dpop, ct);
        Assert.Equal("invalid_grant", wrongCode.Body.GetProperty("error").GetString());
        var txCode = await WalletProtocol.TxCodeAsync(home, sim, email, draft.GetProperty("id").GetGuid(), ct);
        var token = await WalletProtocol.TokenAsync(tt, issuer, code, txCode, dpop, ct);
        Assert.True(token.Status == HttpStatusCode.OK, token.Body.GetRawText());
        Assert.Equal("DPoP", token.Body.GetProperty("token_type").GetString());
        var accessToken = token.Body.GetProperty("access_token").GetString()!;
        Assert.Equal("invalid_grant", (await WalletProtocol.TokenAsync(tt, issuer, code, txCode, dpop, ct)).Body.GetProperty("error").GetString());

        using var holder = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        // The token is bound to the DPoP key: another key cannot use it.
        using var thief = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WalletProtocol.IssueAsync(tt, issuer, accessToken, thief, holder, issuer, ct)).Status);
        var credential = await WalletProtocol.IssueAsync(tt, issuer, accessToken, dpop, holder, issuer, ct);
        Assert.True(credential.Status == HttpStatusCode.OK, credential.Body.GetRawText());
        var sdJwt = credential.Body.GetProperty("credentials")[0].GetProperty("credential").GetString()!;
        Assert.Contains("authorisation_number", Holder.DisclosableClaims(sdJwt));
        Assert.DoesNotContain(passport, SdJwtParts.Parse(sdJwt).IssuerJwt.Split('.').Select(p => p.Length % 4 == 1 ? string.Empty : Base64UrlEncoder.Decode(p)).Aggregate(string.Concat), StringComparison.Ordinal);

        // The access token cannot issue a second credential; a nonce cannot be replayed.
        Assert.Equal(HttpStatusCode.Unauthorized, (await WalletProtocol.IssueAsync(tt, issuer, accessToken, dpop, holder, issuer, ct)).Status);

        // After issuing, the traveller gets a fresh offer for another device.
        var refreshed = (await PilotStack.WaitForAsync(() => TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct), d => d.Single().GetProperty("walletOffer").GetString() != offerUri, "fresh wallet offer")).Single();
        var secondCode = WalletProtocol.ReadOffer(refreshed.GetProperty("walletOffer").GetString()!).Code;

        // A border verifier receives the authorisation number only, bound to its nonce.
        var presentation = Holder.Present(sdJwt, ["authorisation_number"], holder, "tt-border-verifier", "v-nonce-1", DateTimeOffset.UtcNow);
        // ADR-027: the credential and the status list are ES256 under the TT credential CA, carried in x5c.
        var keys = IssuerTrust.FromRoots(stack.CredentialRoots("TT"));
        var verified = await CredentialVerifier.VerifyPresentationAsync(presentation, keys, issuer, CredentialProtocol.AuthorisationVct, "tt-border-verifier", "v-nonce-1", DateTimeOffset.UtcNow);
        Assert.Equal(["authorisation_number"], verified.Disclosed.Keys);
        Assert.Equal("TT", verified.Visible["destination"]!.GetValue<string>());
        Assert.DoesNotContain(passport, presentation.Split('~').Skip(1).Select(d => d.Length == 0 || d.Contains('.') ? string.Empty : Base64UrlEncoder.Decode(d)).Aggregate(string.Concat), StringComparison.Ordinal);
        var status = verified.Status!;
        Assert.Equal(issuer + "/statuslists/1", status.Uri);
        Assert.Equal(TokenStatus.Valid, (await StatusAsync(tt, keys, status, ct)).StatusOf(status.Index));

        // The destination suspends: the status list says so, the traveller's offer is withdrawn.
        var supervisor = await TravellerFlow.SignedInAsync(stack, "TT", "supervisor@tt.vnti.test");
        var number = verified.Disclosed["authorisation_number"]!.GetValue<string>();
        var authorisationId = (await supervisor.GetFromJsonAsync<JsonElement>("/api/countries/TT/authorisations", ct)).EnumerateArray().Single(a => a.GetProperty("authorisationNumber").GetString() == number).GetProperty("id").GetGuid();
        (await supervisor.PostAsJsonAsync($"/api/countries/TT/authorisations/{authorisationId}/status", new { status = "Suspended", reasonCode = "new-information", note = "Synthetic check pending" }, ct)).EnsureSuccessStatusCode();
        var snapshot = await StatusAsync(tt, keys, status, ct);
        Assert.Equal(TokenStatus.Suspended, snapshot.StatusOf(status.Index));
        Assert.False(snapshot.IsExpired(DateTimeOffset.UtcNow.AddHours(23)));
        Assert.True(snapshot.IsExpired(DateTimeOffset.UtcNow.AddHours(25)));
        Assert.Equal("invalid_grant", (await WalletProtocol.TokenAsync(tt, issuer, secondCode, "000000", dpop, ct)).Body.GetProperty("error").GetString());
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct), d => d[0].GetProperty("walletOffer").ValueKind == JsonValueKind.Null, "offer withdrawn at home");

        // Reinstated: valid again, and a new offer reaches the traveller.
        (await supervisor.PostAsJsonAsync($"/api/countries/TT/authorisations/{authorisationId}/status", new { status = "Active", reasonCode = "issue-resolved" }, ct)).EnsureSuccessStatusCode();
        Assert.Equal(TokenStatus.Valid, (await StatusAsync(tt, keys, status, ct)).StatusOf(status.Index));
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct), d => d[0].GetProperty("walletOffer").ValueKind == JsonValueKind.String, "offer after reinstatement");

        // Wrong proof audience is refused with the protocol error.
        var reinstated = await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct), d => d[0].GetProperty("walletOffer").GetString() is { } o && o != refreshed.GetProperty("walletOffer").GetString(), "new offer");
        var thirdCode = WalletProtocol.ReadOffer(reinstated[0].GetProperty("walletOffer").GetString()!).Code;
        var token2Response = await WalletProtocol.TokenAsync(tt, issuer, thirdCode, await WalletProtocol.TxCodeAsync(home, sim, email, draft.GetProperty("id").GetGuid(), ct), dpop, ct);
        Assert.True(token2Response.Status == HttpStatusCode.OK, token2Response.Body.GetRawText());
        var token2 = token2Response.Body.GetProperty("access_token").GetString()!;
        var wrongAudience = await WalletProtocol.IssueAsync(tt, issuer, token2, dpop, holder, "https://elsewhere.example", ct);
        Assert.Equal("invalid_proof", wrongAudience.Body.GetProperty("error").GetString());
    }

    private static async Task<StatusListSnapshot> StatusAsync(HttpClient node, IssuerTrust keys, StatusReference status, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(status.Uri).PathAndQuery);
        request.Headers.Accept.ParseAdd(CredentialProtocol.StatusListMediaType);
        var response = await node.SendAsync(request, ct);
        Assert.Equal(CredentialProtocol.StatusListMediaType, response.Content.Headers.ContentType?.MediaType);
        return await StatusListToken.ReadAsync(await response.Content.ReadAsStringAsync(ct), keys, status.Uri, DateTimeOffset.UtcNow, "http://node-tt");
    }
}
