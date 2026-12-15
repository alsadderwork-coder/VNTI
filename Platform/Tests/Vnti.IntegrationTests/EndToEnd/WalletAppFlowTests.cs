using System.Net.Http.Json;
using System.Text.Json;
using Vnti.Credentials;
using Vnti.Wallet.Core;

namespace Vnti.IntegrationTests.EndToEnd;

/// <summary>
/// The mobile wallet's protocol core (ADR-026) against a pilot node, as the app drives it: receive the offer the
/// traveller portal shows, verify and store the credential, answer a border verifier with only the claims the
/// traveller approved, decline a carrier request, and remove the credential with its key.
/// </summary>
public sealed class WalletAppFlowTests(PostgresFixture postgres)
{
    [Fact]
    public async Task The_wallet_receives_presents_and_declines_against_a_destination_node()
    {
        await using var stack = await PilotStack.StartAsync(postgres);
        var ct = TestContext.Current.CancellationToken;
        var hub = stack.Client("hub");
        var sim = stack.Client("simulators");
        await PilotStack.WaitForAsync(() => hub.GetFromJsonAsync<JsonElement>("/catalogue", ct), c => c.GetArrayLength() == 2, "catalogue mirror");
        PilotStack.UseToken(hub, await TravellerFlow.RegisterAndSignInAsync(hub, sim, $"app-{Guid.NewGuid():N}@example.test", ct));
        var passport = $"AP{Random.Shared.Next(1000000, 9999999)}";
        await TravellerFlow.ActivateProfileAsync(hub, "Huda", $"Mobile{Guid.NewGuid():N}"[..12], passport, ct);
        await TravellerFlow.ApplyAndPayAsync(hub, sim, ["AE"], ct);
        var draft = (await PilotStack.WaitForAsync(() => TravellerFlow.WaitForStatusAsync(hub, "AE", "Granted", ct), d => d.Single().TryGetProperty("walletOffer", out var o) && o.ValueKind == JsonValueKind.String, "wallet offer")).Single();

        var keys = new InMemoryHolderKeyStore();
        var store = new InMemoryCredentialStore();
        var wallet = new WalletClient(stack.Client("AE"), keys, store, new StaticTrustAnchors(new Dictionary<string, IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>> { ["http://node-ae"] = stack.CredentialRoots("AE") }), TimeProvider.System, new WalletOptions { AllowHttp = true });

        // Issuance: metadata, token, nonce, proof, credential; verified and bound to the wallet's new key.
        var credential = await wallet.ReceiveOfferAsync(draft.GetProperty("walletOffer").GetString()!, ct);
        Assert.Equal(CredentialProtocol.AuthorisationVct, credential.Vct);
        Assert.Equal("http://node-ae", credential.Issuer);
        Assert.Contains("document_number", credential.DisclosableClaims);
        Assert.NotNull(credential.ValidUntil);
        Assert.Single(await store.ListAsync(ct));

        // The same offer cannot be used twice, and the failed attempt leaves no key or credential behind.
        var reused = await Assert.ThrowsAsync<WalletException>(() => wallet.ReceiveOfferAsync(draft.GetProperty("walletOffer").GetString()!, ct));
        Assert.Equal("invalid_grant", reused.Code);
        Assert.Single(await store.ListAsync(ct));

        // Border: the traveller approves the names and the authorisation number but not the document number.
        var border = stack.Secrets.Verifiers.Single(v => v.Country == "AE" && v.ClaimSet == "border");
        var borderClient = await PresentationTests.VerifierAsync(stack, border.ClientId, border.PrivateKeyPath, credential.Issuer, ct);
        var start = await (await borderClient.PostAsync("/api/countries/AE/presentations", null, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        var plan = await wallet.PreparePresentationAsync(start.GetProperty("authorizationRequest").GetString()!, ct);
        Assert.Equal("http://node-ae", plan.Verifier);
        Assert.Equal(credential, Assert.Single(plan.Candidates));
        Assert.Contains("document_number", plan.Request.RequestedClaims);

        // Claims outside the request are refused by the wallet before anything is sent.
        var overShare = await Assert.ThrowsAsync<WalletException>(() => wallet.PresentAsync(plan, credential, ["authorisation_number", "date_of_birth"], ct));
        Assert.Equal("invalid_request", overShare.Code);

        await wallet.PresentAsync(plan, credential, ["authorisation_number", "given_name", "family_name"], ct);
        var outcome = await borderClient.GetFromJsonAsync<JsonElement>($"/api/countries/AE/presentations/{start.GetProperty("id").GetGuid()}", ct);
        Assert.Equal(("completed", "authorised"), (outcome.GetProperty("status").GetString(), outcome.GetProperty("result").GetString()));
        Assert.Equal("Huda", outcome.GetProperty("claims").GetProperty("given_name").GetString(), ignoreCase: true);
        Assert.False(outcome.GetProperty("claims").TryGetProperty("document_number", out _));

        // Answering the same request again is refused by the verifier.
        Assert.Equal("invalid_request", (await Assert.ThrowsAsync<WalletException>(() => wallet.PresentAsync(plan, credential, ["authorisation_number"], ct))).Code);

        // Carrier: the traveller declines; the verifier sees a failed session instead of waiting for it to expire.
        var carrier = stack.Secrets.Verifiers.Single(v => v.Country == "AE" && v.ClaimSet == "carrier");
        var carrierClient = await PresentationTests.VerifierAsync(stack, carrier.ClientId, carrier.PrivateKeyPath, credential.Issuer, ct);
        var carrierStart = await (await carrierClient.PostAsync("/api/countries/AE/presentations", null, ct)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
        await wallet.DeclineAsync(await wallet.PreparePresentationAsync(carrierStart.GetProperty("authorizationRequest").GetString()!, ct), ct);
        var declined = await carrierClient.GetFromJsonAsync<JsonElement>($"/api/countries/AE/presentations/{carrierStart.GetProperty("id").GetGuid()}", ct);
        Assert.Equal("failed", declined.GetProperty("status").GetString());

        // Removing the credential removes its holder key.
        await wallet.RemoveAsync(credential, ct);
        Assert.Empty(await store.ListAsync(ct));
        await Assert.ThrowsAsync<WalletException>(() => keys.GetAsync(credential.KeyId, ct));
    }
}
