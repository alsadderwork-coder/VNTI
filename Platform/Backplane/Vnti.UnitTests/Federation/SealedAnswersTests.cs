using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;
using Vnti.Contracts.Credentials;
using Vnti.Contracts.Federation;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Services.Applications;

namespace Vnti.UnitTests.Federation;

/// <summary>ADR-037 decision 2: the node's key for sealed answers travels in its root-signed entry; answers open only for their product. Synthetic keys only.</summary>
public sealed class SealedAnswersTests
{
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 15, 14, 0, 0, TimeSpan.Zero));
    private static readonly Party _jmRoot = Party.Create("jm-root");
    private static readonly Party _jmNode = Party.Create("jm-node");

    private static (ECDiffieHellman Key, JsonWebKey Public) AnswerKey()
    {
        var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var q = key.ExportParameters(false).Q;
        var jwk = new JsonWebKey { Kty = JsonWebAlgorithmsKeyTypes.EllipticCurve, Crv = "P-256", X = Base64UrlEncoder.Encode(q.X), Y = Base64UrlEncoder.Encode(q.Y), Use = JsonWebKeyUseNames.Enc, Alg = "ECDH-ES" };
        jwk.Kid = Base64UrlEncoder.Encode(jwk.ComputeJwkThumbprint());
        return (key, jwk);
    }

    [Fact]
    public async Task The_encryption_key_is_published_beside_the_signing_key_and_never_used_to_verify()
    {
        var (_, answerJwk) = AnswerKey();
        var registry = new TrustRegistry(_time);
        registry.PinRoot("JM", [_jmRoot.PublicKey]);
        var entry = TrustEntryIssuer.Sign("JM", "node:JM", "JM", [_jmNode.PublicJwk, answerJwk], _time.GetUtcNow().AddMinutes(-1), _time.GetUtcNow().AddDays(30), _jmRoot.Credentials);
        Assert.Null(await registry.AddSignedEntryAsync(entry));

        Assert.Single(registry.KeysFor("node:JM"));
        Assert.Equal(answerJwk.Kid, registry.EncryptionKeyFor("node:JM")?.Kid);
        Assert.Equal(entry, registry.SignedEntryFor("node:JM"));

        // Revoking the key id withdraws it.
        Assert.Null(await registry.AddSignedRevocationAsync(TrustEntryIssuer.Revoke("JM", "node:JM", "JM", [answerJwk.Kid], _time.GetUtcNow(), _jmRoot.Credentials)));
        Assert.Null(registry.EncryptionKeyFor("node:JM"));
    }

    [Fact]
    public void Sealed_answers_open_only_with_the_key_and_for_the_product_they_were_given_for()
    {
        var (key, publicJwk) = AnswerKey();
        var (other, _) = AnswerKey();
        var jwk = System.Text.Json.Nodes.JsonNode.Parse($$"""{"kty":"EC","crv":"P-256","x":"{{publicJwk.X}}","y":"{{publicJwk.Y}}","kid":"{{publicJwk.Kid}}"}""")!.AsObject();
        var sealedAnswers = SealedAnswers.Seal("JM-VISIT", new Dictionary<string, string> { ["purpose"] = "Tourism" }, jwk);

        Assert.Equal(publicJwk.Kid, SealedAnswers.KeyIdOf(sealedAnswers));
        Assert.DoesNotContain("Tourism", sealedAnswers, StringComparison.Ordinal);
        Assert.Equal("Tourism", SealedAnswers.Open(sealedAnswers, "JM-VISIT", key, publicJwk.Kid)["purpose"]);
        Assert.Throws<CredentialException>(() => SealedAnswers.Open(sealedAnswers, "TT-VISIT", key, publicJwk.Kid));
        Assert.ThrowsAny<Exception>(() => SealedAnswers.Open(sealedAnswers, "JM-VISIT", other, publicJwk.Kid));
        Assert.Null(SealedAnswers.KeyIdOf("not-a-jwe"));
    }

    /// <summary>ADR-095: the home country's risk level reaches the destination's officer only; one that cannot be read is left out and never stops the case.</summary>
    [Fact]
    public void The_home_countrys_risk_level_opens_only_at_the_destination()
    {
        var (key, publicJwk) = AnswerKey();
        var (other, _) = AnswerKey();
        var jwk = System.Text.Json.Nodes.JsonNode.Parse($$"""{"kty":"EC","crv":"P-256","x":"{{publicJwk.X}}","y":"{{publicJwk.Y}}","kid":"{{publicJwk.Kid}}"}""")!.AsObject();
        var package = Package(SealedAnswers.Seal("JM-VISIT", new Dictionary<string, string> { ["homeAssessment"] = """{"country":"JO","state":"level","level":"low","note":"Synthetic note"}""" }, jwk));

        var opened = new NodeAnswerKey(key, publicJwk.Kid).OpenHomeAssessment(package);
        Assert.Equal(new HomeAssessmentV1("JO", HomeAssessmentV1.Given, "low", "Synthetic note"), opened.HomeAssessment);
        Assert.Null(opened.SealedHomeAssessment);

        foreach (var node in new[] { new NodeAnswerKey(other, publicJwk.Kid), new NodeAnswerKey(null, null) })
        {
            var unread = node.OpenHomeAssessment(package);
            Assert.Null(unread.HomeAssessment);
            Assert.Null(unread.SealedHomeAssessment);
        }

        Assert.Null(new NodeAnswerKey(key, publicJwk.Kid).OpenHomeAssessment(package with { SealedHomeAssessment = "not-a-jwe" }).HomeAssessment);
    }

    private static SubmissionPackageV1 Package(string closed) => new(Guid.NewGuid(), Guid.NewGuid(), "subject", "JM-VISIT", 1, false,
        null!, null!, [], new Dictionary<string, string>(), Guid.NewGuid(), [], SealedHomeAssessment: closed);

    [Fact]
    public async Task The_app_accepts_an_answer_key_only_from_the_destination_root_it_pins()
    {
        var (_, answerJwk) = AnswerKey();
        var (_, otherJwk) = AnswerKey();
        var now = _time.GetUtcNow();
        var entry = TrustEntryIssuer.Sign("JM", "node:JM", "JM", [_jmNode.PublicJwk, answerJwk], now.AddMinutes(-1), now.AddDays(30), _jmRoot.Credentials);
        var rootJson = System.Text.Json.JsonSerializer.Serialize(_jmRoot.PublicJwk);
        var pinned = Vnti.Wallet.Core.PinnedCountryRoots.Parse($$"""{"roots":[{"authority":"JM","keys":[{{rootJson}}]},{"authority":"operator","keys":[]}]}""");
        static System.Text.Json.Nodes.JsonObject Served(JsonWebKey k) => System.Text.Json.Nodes.JsonNode.Parse($$"""{"kty":"EC","crv":"P-256","x":"{{k.X}}","y":"{{k.Y}}","kid":"{{k.Kid}}"}""")!.AsObject();

        Assert.Equal(["JM"], pinned.Countries);
        var accepted = await pinned.VerifyAnswerKeyAsync("JM", Served(answerJwk), entry, now);
        Assert.Equal(answerJwk.X, accepted["x"]!.GetValue<string>());

        // A key the home service swapped in, another country's root, an unpinned country, or an expired entry are refused.
        await Assert.ThrowsAsync<Vnti.Wallet.Core.WalletException>(() => pinned.VerifyAnswerKeyAsync("JM", Served(otherJwk), entry, now));
        var forged = TrustEntryIssuer.Sign("JM", "node:JM", "JM", [_jmNode.PublicJwk, otherJwk], now.AddMinutes(-1), now.AddDays(30), Party.Create("not-jm").Credentials);
        await Assert.ThrowsAsync<Vnti.Wallet.Core.WalletException>(() => pinned.VerifyAnswerKeyAsync("JM", Served(otherJwk), forged, now));
        await Assert.ThrowsAsync<Vnti.Wallet.Core.WalletException>(() => pinned.VerifyAnswerKeyAsync("TT", Served(answerJwk), entry, now));
        await Assert.ThrowsAsync<Vnti.Wallet.Core.WalletException>(() => pinned.VerifyAnswerKeyAsync("JM", Served(answerJwk), entry, now.AddDays(31)));
    }

    private sealed record Party(RsaSecurityKey PublicKey, JsonWebKey PublicJwk, SigningCredentials Credentials)
    {
        public static Party Create(string name)
        {
            var rsa = RSA.Create(2048);
            var publicKey = new RsaSecurityKey(rsa.ExportParameters(false));
            var publicJwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(publicKey);
            var kid = $"{name}-{Base64UrlEncoder.Encode(publicJwk.ComputeJwkThumbprint())}";
            publicKey.KeyId = kid;
            publicJwk.Kid = kid;
            publicJwk.Alg = SecurityAlgorithms.RsaSha256;
            return new Party(publicKey, publicJwk, new SigningCredentials(new RsaSecurityKey(rsa) { KeyId = kid }, SecurityAlgorithms.RsaSha256));
        }
    }
}
