using System.Net.Http.Json;
using System.Text.Json;
using Vnti.Contracts.Credentials;
using Vnti.Wallet.Core;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// The mobile wallet's protocol core (ADR-026, ADR-027) against a pilot node, as the app drives it: attest its keys
/// at the home service, receive the credential through the authorisation code flow with sign-in at the home service and through a
/// cross-device offer with the e-mailed transaction code, verify and store the credential, answer a border verifier with only the claims the
/// traveller approved, decline a carrier request, and remove the credential with its key.
/// </summary>
public sealed class WalletAppFlowTests(PostgresFixture postgres)
{
    [Fact]
    public async Task The_wallet_receives_presents_and_declines_against_a_destination_node()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var home = stack.Client("home-tt"); // ADR-051: a visitor applying to TT is hosted by TT
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        var email = $"app-{Guid.NewGuid():N}@example.test";
        PilotStack.UseToken(home, await TravellerFlow.RegisterAndSignInAsync(home, sim, email, ct));
        var passport = $"AP{Random.Shared.Next(1000000, 9999999)}";
        await TravellerFlow.ActivateProfileAsync(home, "Huda", $"Mobile{Guid.NewGuid():N}"[..12], passport, ct);
        await TravellerFlow.ApplyAndPayAsync(home, sim, ["TT"], ct);
        var draft = (await PilotStack.WaitForAsync(() => TravellerFlow.WaitForStatusAsync(home, "TT", "Granted", ct), d => d.Single().TryGetProperty("walletOffer", out var o) && o.ValueKind == JsonValueKind.String, "wallet offer")).Single();

        // The phone reaches the home service (wallet provider) and the node; keys are StrongBox keys with attestation chains.
        var phone = stack.RoutedClient();
        var keys = new SimulatedAndroidKeyStore(stack.Secrets.Android.TestRootKeyPath, stack.Secrets.Android.TestRootPath);
        var store = new InMemoryCredentialStore();
        var anchors = new StaticTrustAnchors(new Dictionary<string, IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> { ["http://node-tt"] = stack.CredentialRoots("TT") });
        var provider = new HomeWalletProvider(phone, () => new Uri("http://home-tt"));
        var wallet = new WalletClient(phone, keys, store, anchors, TimeProvider.System, new WalletOptions { AllowHttp = true, HomeCountry = () => "TT" }, provider);

        // ADR-027: the offer carries both grants; the app uses the authorisation code flow with sign-in at the home service.
        var offerLink = draft.GetProperty("walletOffer").GetString()!;
        var offer = await wallet.ReadOfferAsync(offerLink, ct);
        Assert.NotNull(offer.TxCode);
        Assert.NotNull(offer.IssuerState);
        using var session = await wallet.BeginAuthorizationAsync(offer.CredentialIssuer, offer.IssuerState, offer.CredentialConfigurationIds, ct);
        var credential = await wallet.CompleteAuthorizationAsync(session, await SignInAtHomeAsync(phone, home, session, null, ct), ct);
        Assert.Equal(CredentialProtocol.AuthorisationVct, credential.Vct);
        Assert.Equal("http://node-tt", credential.Issuer);
        Assert.Contains("document_number", credential.DisclosableClaims);
        Assert.NotNull(credential.ValidUntil);
        Assert.Single(await store.ListAsync(ct));

        // The offer's issuer_state was used: a second flow from it is refused, and the failed attempt leaves no credential.
        var reused = await Assert.ThrowsAsync<WalletException>(() => wallet.BeginAuthorizationAsync(offer.CredentialIssuer, offer.IssuerState, offer.CredentialConfigurationIds, ct));
        Assert.Equal("invalid_request", reused.Code);
        Assert.Single(await store.ListAsync(ct));

        // Cross-device: the fresh offer with the e-mailed transaction code; a wrong code is refused.
        var fresh = await PilotStack.WaitForAsync(() => home.GetFromJsonAsync<JsonElement>("/api/traveller/applications", ct), d => d[0].GetProperty("walletOffer").GetString() is { } o && o != offerLink, "fresh offer");
        var freshLink = fresh[0].GetProperty("walletOffer").GetString()!;
        Assert.Equal("tx_code_required", (await Assert.ThrowsAsync<WalletException>(() => wallet.ReceiveOfferAsync(freshLink, null, ct))).Code);
        Assert.Equal("invalid_grant", (await Assert.ThrowsAsync<WalletException>(() => wallet.ReceiveOfferAsync(freshLink, "999999", ct))).Code);
        var txCode = await WalletProtocol.TxCodeAsync(home, sim, email, draft.GetProperty("id").GetGuid(), ct);
        var crossDevice = await wallet.ReceiveOfferAsync(freshLink, txCode, ct);
        await wallet.RemoveAsync(crossDevice, ct);
        Assert.Single(await store.ListAsync(ct));

        // Wallet-initiated sign-in for a second device: the traveller picks the granted application at the home service.
        using var second = await wallet.BeginAuthorizationAsync("http://node-tt", null, null, ct);
        var secondCredential = await wallet.CompleteAuthorizationAsync(second, await SignInAtHomeAsync(phone, home, second, draft.GetProperty("id").GetGuid(), ct), ct);
        Assert.NotEqual(credential.KeyId, secondCredential.KeyId);
        await wallet.RemoveAsync(secondCredential, ct);

        // The wallet provider attests StrongBox keys as iso_18045_high and refuses a chain with another challenge.
        var challenge = await provider.ChallengeAsync(ct);
        using var attested = await keys.CreateAsync("probe", challenge, ct);
        var evidence = new KeyEvidence((await keys.AttestationChainAsync("probe", ct))!.Select(Convert.ToBase64String).ToList(), null, null);
        Assert.Equal(KeyAttestation.High, (await provider.AttestAsync(new AttestationRequest(challenge, evidence, [evidence]), ct)).KeyStorage);
        var otherChallenge = await provider.ChallengeAsync(ct);
        Assert.Equal("wallet_provider_refused", (await Assert.ThrowsAsync<WalletException>(() => provider.AttestAsync(new AttestationRequest(otherChallenge + "x", evidence, []), ct))).Code);

        // Border: the traveller approves the names and the authorisation number but not the document number.
        var border = stack.Secrets.Verifiers.Single(v => v.Country == "TT" && v.ClaimSet == "border");
        var borderClient = await PresentationTests.VerifierAsync(stack, border.ClientId, border.PrivateKeyPath, credential.Issuer, ct);
        var start = await (await borderClient.PostAsync("/api/countries/TT/presentations", null, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        var plan = await wallet.PreparePresentationAsync(start.GetProperty("authorizationRequest").GetString()!, ct);
        Assert.Equal("http://node-tt", plan.Verifier);
        Assert.Equal(credential, Assert.Single(plan.Candidates));
        Assert.Contains("document_number", plan.Request.RequestedClaims);

        // Claims outside the request are refused by the wallet before anything is sent.
        var overShare = await Assert.ThrowsAsync<WalletException>(() => wallet.PresentAsync(plan, credential, ["authorisation_number", "date_of_birth"], ct));
        Assert.Equal("invalid_request", overShare.Code);

        await wallet.PresentAsync(plan, credential, ["authorisation_number", "given_name", "family_name"], ct);
        var outcome = await borderClient.GetFromJsonAsync<JsonElement>($"/api/countries/TT/presentations/{start.GetProperty("id").GetGuid()}", ct);
        Assert.Equal(("completed", "authorised"), (outcome.GetProperty("status").GetString(), outcome.GetProperty("result").GetString()));
        Assert.Equal("Huda", outcome.GetProperty("claims").GetProperty("given_name").GetString(), ignoreCase: true);
        Assert.False(outcome.GetProperty("claims").TryGetProperty("document_number", out _));

        // Answering the same request again is refused by the verifier.
        Assert.Equal("invalid_request", (await Assert.ThrowsAsync<WalletException>(() => wallet.PresentAsync(plan, credential, ["authorisation_number"], ct))).Code);

        // Carrier: the traveller declines; the verifier sees a failed session instead of waiting for it to expire.
        var carrier = stack.Secrets.Verifiers.Single(v => v.Country == "TT" && v.ClaimSet == "carrier");
        var carrierClient = await PresentationTests.VerifierAsync(stack, carrier.ClientId, carrier.PrivateKeyPath, credential.Issuer, ct);
        var carrierStart = await (await carrierClient.PostAsync("/api/countries/TT/presentations", null, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        await wallet.DeclineAsync(await wallet.PreparePresentationAsync(carrierStart.GetProperty("authorizationRequest").GetString()!, ct), ct);
        var declined = await carrierClient.GetFromJsonAsync<JsonElement>($"/api/countries/TT/presentations/{carrierStart.GetProperty("id").GetGuid()}", ct);
        Assert.Equal("failed", declined.GetProperty("status").GetString());

        // Removing the credential removes its holder key.
        await wallet.RemoveAsync(credential, ct);
        Assert.Empty(await store.ListAsync(ct));
        await Assert.ThrowsAsync<WalletException>(() => keys.GetAsync(credential.KeyId, ct));
    }

    /// <summary>
    /// Plays the browser tab and the traveller portal: the node sends the browser to the home service sign-in page, the signed-in
    /// traveller approves, the home service sends the browser back to the node, which redirects to the app with the code.
    /// </summary>
    internal static async Task<string> SignInAtHomeAsync(HttpClient browser, HttpClient signedInHome, AuthorizationSession session, Guid? draftId, CancellationToken ct)
    {
        using var toPortal = await browser.GetAsync(session.AuthorizationUrl, ct);
        Assert.Equal(System.Net.HttpStatusCode.Redirect, toPortal.StatusCode);
        var portal = toPortal.Headers.Location!.ToString();
        Assert.StartsWith("http://portal-tt.test/wallet/authorize", portal); // ADR-051: TT holds this visitor's profile
        var query = portal[(portal.IndexOf('?') + 1)..].Split('&').Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
        var approval = await (await signedInHome.PostAsJsonAsync("/api/traveller/wallet/approve", new { node = query["node"], request = Guid.ParseExact(query["request"], "N"), state = query["state"], draftId }, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        using var back = await browser.GetAsync(approval.GetProperty("redirect").GetString(), ct);
        Assert.Equal(System.Net.HttpStatusCode.Redirect, back.StatusCode);
        var callback = back.Headers.Location!.ToString();
        Assert.StartsWith(session.RedirectUri, callback);
        return callback;
    }
}
