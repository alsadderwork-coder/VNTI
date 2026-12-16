using System.Net;
using System.Text.Json.Nodes;
using Vnti.Contracts.Credentials;
using Vnti.Wallet.Core;

namespace Vnti.UnitTests.Wallet;

public sealed class WalletCoreTests
{
    private static string Offer(JsonObject grant, string issuer = "https://node-tt.example") => CredentialProtocol.CredentialOfferScheme + "?credential_offer=" + Uri.EscapeDataString(new JsonObject
    {
        ["credential_issuer"] = issuer,
        ["credential_configuration_ids"] = new JsonArray("vnti_destination_authorisation"),
        ["grants"] = new JsonObject { [CredentialProtocol.PreAuthorizedCodeGrant] = grant },
    }.ToJsonString());

    [Fact]
    public void An_offer_by_value_is_read()
    {
        var (offer, reference) = CredentialOffer.ParseLink(Offer(new JsonObject { ["pre-authorized_code"] = "code-1" }));
        Assert.Null(reference);
        Assert.Equal(("https://node-tt.example", "code-1"), (offer!.CredentialIssuer, offer.PreAuthorizedCode));
        Assert.Equal(["vnti_destination_authorisation"], offer.CredentialConfigurationIds);
    }

    [Fact]
    public void An_offer_by_reference_returns_its_uri()
    {
        var (offer, reference) = CredentialOffer.ParseLink(CredentialProtocol.CredentialOfferScheme + "?credential_offer_uri=" + Uri.EscapeDataString("https://node-tt.example/offers/1"));
        Assert.Null(offer);
        Assert.Equal("https://node-tt.example/offers/1", reference);
    }

    [Fact]
    public void Offers_carry_the_transaction_code_and_the_issuer_state()
    {
        var withCode = CredentialOffer.ParseLink(Offer(new JsonObject { ["pre-authorized_code"] = "c", ["tx_code"] = new JsonObject { ["input_mode"] = "numeric", ["length"] = 6, ["description"] = "e-mailed code" } })).Offer!;
        Assert.Equal(new TxCodeRequirement("numeric", 6, "e-mailed code"), withCode.TxCode);
        Assert.False(withCode.AuthorizationCodeGrant);

        var json = new JsonObject
        {
            ["credential_issuer"] = "https://node-tt.example",
            ["credential_configuration_ids"] = new JsonArray("vnti_destination_authorisation"),
            ["grants"] = new JsonObject { ["authorization_code"] = new JsonObject { ["issuer_state"] = "s-1" } },
        };
        var signIn = CredentialOffer.Parse(json.ToJsonString());
        Assert.Equal(("s-1", true, (string?)null), (signIn.IssuerState, signIn.AuthorizationCodeGrant, signIn.PreAuthorizedCode));
        Assert.Equal("invalid_offer", Assert.Throws<WalletException>(() => CredentialOffer.ParseLink("https://node-tt.example/?credential_offer={}")).Code);
    }

    [Theory]
    [InlineData("https://node-tt.example", "https://node-tt.example/.well-known/openid-credential-issuer")]
    [InlineData("https://node-tt.example/", "https://node-tt.example/.well-known/openid-credential-issuer")]
    [InlineData("https://gov.example/tt/issuer", "https://gov.example/.well-known/openid-credential-issuer/tt/issuer")]
    public void Well_known_uris_put_the_segment_between_authority_and_path(string identifier, string expected) =>
        Assert.Equal(expected, WalletClient.WellKnown(identifier, "openid-credential-issuer"));

    [Fact]
    public async Task Http_issuers_are_refused_unless_allowed()
    {
        using var http = new HttpClient(new NoNetwork());
        var wallet = new WalletClient(http, new InMemoryHolderKeyStore(), new InMemoryCredentialStore(), new StaticTrustAnchors(new Dictionary<string, IReadOnlyList<System.Security.Cryptography.X509Certificates.X509Certificate2>>()), TimeProvider.System, new WalletOptions());
        var offer = Offer(new JsonObject { ["pre-authorized_code"] = "c" }, "http://node-tt.example");
        var error = await Assert.ThrowsAsync<WalletException>(() => wallet.ReceiveOfferAsync(offer, null, TestContext.Current.CancellationToken));
        Assert.Equal("insecure_endpoint", error.Code);
    }

    [Fact]
    public async Task Holder_keys_are_kept_per_id_and_removed()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new InMemoryHolderKeyStore();
        using var created = await store.CreateAsync("k1", null, ct);
        using var read = await store.GetAsync("k1", ct);
        Assert.Equal(EcJwk.Thumbprint(EcJwk.PublicJwk(created)), EcJwk.Thumbprint(EcJwk.PublicJwk(read)));
        Assert.Equal("key_exists", (await Assert.ThrowsAsync<WalletException>(() => store.CreateAsync("k1", null, ct))).Code);
        await store.DeleteAsync("k1", ct);
        Assert.Equal("key_missing", (await Assert.ThrowsAsync<WalletException>(() => store.GetAsync("k1", ct))).Code);
    }

    private sealed class NoNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
    }
}
