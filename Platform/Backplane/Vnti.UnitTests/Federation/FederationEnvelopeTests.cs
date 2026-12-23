using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using Vnti.Contracts.Federation;

namespace Vnti.UnitTests.Federation;

/// <summary>
/// Federation protocol spike: per-process signing, country-root trust entries, replay protection.
/// Synthetic deployments: home, node:JM, node:TT. No real keys or data.
/// </summary>
public sealed class FederationEnvelopeTests
{
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));
    private static readonly Party _operatorRoot = Party.Create("operator-root");
    private static readonly Party _jmRoot = Party.Create("jm-root");
    private static readonly Party _ttRoot = Party.Create("tt-root");
    private static readonly Party _jmHome = Party.Create("jm-home-key");
    private static readonly Party _jmNode = Party.Create("jm-node-key");
    private static readonly Party _ttNode = Party.Create("tt-node-key");

    private static readonly FederationMessage Message = new(
        "Application.SubmissionPackage",
        "pre-clearance-application",
        "corr-1",
        JsonSerializer.SerializeToElement(new { draftId = "d-1", version = 1, fields = new { givenName = "SYNTHETIC" } }));

    private string Entry(Party root, string authority, string deploymentId, string? country, Party deploymentKey) =>
        TrustEntryIssuer.Sign(authority, deploymentId, country, [deploymentKey.PublicJwk], _time.GetUtcNow().AddMinutes(-1), _time.GetUtcNow().AddDays(30), root.Credentials);

    private async Task<TrustRegistry> RegistryAsync()
    {
        var registry = new TrustRegistry(_time);
        registry.PinRoot(FederationProtocol.OperatorAuthority, [_operatorRoot.PublicKey]);
        registry.PinRoot("JM", [_jmRoot.PublicKey]);
        registry.PinRoot("TT", [_ttRoot.PublicKey]);
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_jmRoot, "JM", FederationProtocol.HomeDeploymentId("JM"), "JM", _jmHome)));
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_jmRoot, "JM", "node:JM", "JM", _jmNode)));
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_ttRoot, "TT", "node:TT", "TT", _ttNode)));
        return registry;
    }

    private EnvelopeSigner HomeSigner(Party? key = null) => new(FederationProtocol.HomeDeploymentId("JM"), (key ?? _jmHome).Credentials, _time);

    private async Task<EnvelopeVerifier> SaVerifierAsync() =>
        new("node:JM", await RegistryAsync(), new InMemoryReplayCache(_time), _time);

    [Fact]
    public async Task Home_service_to_node_message_verifies_and_round_trips_the_payload()
    {
        var verifier = await SaVerifierAsync();
        var result = await verifier.VerifyAsync(HomeSigner().Sign("node:JM", Message));

        Assert.True(result.IsValid, result.Detail);
        Assert.Equal("home:JM", result.Message!.Sender);
        Assert.Equal("Application.SubmissionPackage", result.Message.Message.MessageType);
        Assert.Equal("SYNTHETIC", result.Message.Message.Payload.GetProperty("fields").GetProperty("givenName").GetString());
    }

    [Fact]
    public async Task A_package_with_10_MB_of_documents_is_accepted()
    {
        var file = Convert.ToBase64String(new byte[10 * 1024 * 1024]);
        var message = Message with { Payload = JsonSerializer.SerializeToElement(new { attachments = new[] { new { contentBase64 = file } } }) };

        var envelope = HomeSigner().Sign("node:JM", message);
        var result = await (await SaVerifierAsync()).VerifyAsync(envelope);

        Assert.True(envelope.Length < FederationProtocol.MaxEnvelopeBytes);
        Assert.True(result.IsValid, result.Detail);
        Assert.Equal(file.Length, result.Message!.Message.Payload.GetProperty("attachments")[0].GetProperty("contentBase64").GetString()!.Length);
    }

    [Fact]
    public async Task Tampered_payload_fails_the_signature()
    {
        var envelope = HomeSigner().Sign("node:JM", Message);
        var parts = envelope.Split('.');
        var payload = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(parts[1])).Replace("SYNTHETIC", "TAMPERED", StringComparison.Ordinal);
        var tampered = $"{parts[0]}.{Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(payload))}.{parts[2]}";

        var result = await (await SaVerifierAsync()).VerifyAsync(tampered);
        Assert.Equal(EnvelopeRejection.BadSignature, result.Rejection);
    }

    [Fact]
    public async Task Message_for_another_node_is_rejected()
    {
        var result = await (await SaVerifierAsync()).VerifyAsync(HomeSigner().Sign("node:TT", Message));
        Assert.Equal(EnvelopeRejection.WrongRecipient, result.Rejection);
    }

    [Fact]
    public async Task Replayed_message_is_rejected()
    {
        var verifier = await SaVerifierAsync();
        var envelope = HomeSigner().Sign("node:JM", Message);
        Assert.True((await verifier.VerifyAsync(envelope)).IsValid);
        Assert.Equal(EnvelopeRejection.Replayed, (await verifier.VerifyAsync(envelope)).Rejection);
    }

    [Fact]
    public async Task Expired_message_is_rejected()
    {
        var verifier = await SaVerifierAsync();
        var envelope = HomeSigner().Sign("node:JM", Message, TimeSpan.FromMinutes(1));
        _time.Advance(TimeSpan.FromMinutes(1) + FederationProtocol.ClockSkew + TimeSpan.FromSeconds(1));
        Assert.Equal(EnvelopeRejection.Expired, (await verifier.VerifyAsync(envelope)).Rejection);
    }

    [Fact]
    public async Task Lifetime_above_protocol_maximum_is_rejected()
    {
        var result = await (await SaVerifierAsync()).VerifyAsync(HomeSigner().Sign("node:JM", Message, TimeSpan.FromHours(1)));
        Assert.Equal(EnvelopeRejection.LifetimeTooLong, result.Rejection);
    }

    [Fact]
    public async Task Message_signed_with_a_key_not_in_the_senders_trust_entry_is_rejected()
    {
        // For example a shared gateway key, or a key the operator holds for a country.
        var result = await (await SaVerifierAsync()).VerifyAsync(HomeSigner(Party.Create("rogue")).Sign("node:JM", Message));
        Assert.Equal(EnvelopeRejection.BadSignature, result.Rejection);
    }

    [Fact]
    public async Task Unknown_sender_is_rejected()
    {
        var signer = new EnvelopeSigner("node:QA", Party.Create("qa").Credentials, _time);
        var result = await (await SaVerifierAsync()).VerifyAsync(signer.Sign("node:JM", Message));
        Assert.Equal(EnvelopeRejection.UnknownSender, result.Rejection);
    }

    [Fact]
    public async Task Node_can_send_to_another_countrys_home_service_with_its_own_key()
    {
        var verifier = new EnvelopeVerifier("home:JM", await RegistryAsync(), new InMemoryReplayCache(_time), _time);
        var signer = new EnvelopeSigner("node:TT", _ttNode.Credentials, _time);
        Assert.True((await verifier.VerifyAsync(signer.Sign("home:JM", Message))).IsValid);
    }

    [Fact]
    public async Task Only_the_countrys_own_root_can_publish_its_home_service()
    {
        // ADR-031: no operator-signed deployment remains; each home service is listed under its own country's root.
        var registry = await RegistryAsync();
        Assert.NotNull(await registry.AddSignedEntryAsync(Entry(_operatorRoot, FederationProtocol.OperatorAuthority, "home:JM", "JM", Party.Create("op"))));
        Assert.NotNull(await registry.AddSignedEntryAsync(Entry(_ttRoot, "TT", "home:JM", "JM", Party.Create("tt"))));
        Assert.Equal([_jmHome.PublicKey.KeyId], registry.KeysFor("home:JM").Select(k => k.KeyId));
        Assert.Equal(["home:JM", "node:JM", "node:TT"], registry.Deployments());
    }

    [Fact]
    public async Task Operator_root_cannot_publish_or_replace_a_country_entry()
    {
        var registry = await RegistryAsync();
        var substitute = Party.Create("operator-substitute");
        var rejection = await registry.AddSignedEntryAsync(Entry(_operatorRoot, FederationProtocol.OperatorAuthority, "node:JM", "JM", substitute));
        Assert.NotNull(rejection);

        // The pinned JM entry still holds the JM node's own key only.
        Assert.Equal([_jmNode.PublicKey.KeyId], registry.KeysFor("node:JM").Select(k => k.KeyId));
    }

    [Fact]
    public async Task One_country_root_cannot_sign_another_countrys_entry()
    {
        var registry = await RegistryAsync();
        Assert.NotNull(await registry.AddSignedEntryAsync(Entry(_ttRoot, "TT", "node:JM", "JM", Party.Create("x"))));
        Assert.NotNull(await registry.AddSignedEntryAsync(Entry(_ttRoot, "JM", "node:JM", "JM", Party.Create("y"))));
    }

    [Fact]
    public async Task Entry_without_a_pinned_root_is_rejected()
    {
        var registry = new TrustRegistry(_time);
        Assert.NotNull(await registry.AddSignedEntryAsync(Entry(_jmRoot, "JM", "node:JM", "JM", _jmNode)));
        Assert.Empty(registry.KeysFor("node:JM"));
    }

    [Fact]
    public void Trust_entries_refuse_private_keys()
    {
        var privateJwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(RSA.Create(3072)));
        Assert.Throws<ArgumentException>(() => TrustEntryIssuer.Sign("JM", "node:JM", "JM", [privateJwk], _time.GetUtcNow(), _time.GetUtcNow().AddDays(1), _jmRoot.Credentials));
    }

    [Fact]
    public async Task A_newer_entry_rotates_keys_and_an_older_one_cannot_roll_back()
    {
        var registry = await RegistryAsync();
        var rotated = Party.Create("jm-node-key-2");
        _time.Advance(TimeSpan.FromHours(1));
        var overlap = TrustEntryIssuer.Sign("JM", "node:JM", "JM", [_jmNode.PublicJwk, rotated.PublicJwk], _time.GetUtcNow().AddMinutes(-1), _time.GetUtcNow().AddDays(30), _jmRoot.Credentials);
        Assert.Null(await registry.AddSignedEntryAsync(overlap));
        Assert.Equal(2, registry.KeysFor("node:JM").Count);

        _time.Advance(TimeSpan.FromHours(1));
        var newOnly = TrustEntryIssuer.Sign("JM", "node:JM", "JM", [rotated.PublicJwk], _time.GetUtcNow().AddMinutes(-1), _time.GetUtcNow().AddDays(30), _jmRoot.Credentials);
        Assert.Null(await registry.AddSignedEntryAsync(newOnly));
        Assert.Equal([rotated.PublicJwk.Kid], registry.KeysFor("node:JM").Select(k => k.KeyId));

        var stale = TrustEntryIssuer.Sign("JM", "node:JM", "JM", [_jmNode.PublicJwk], _time.GetUtcNow().AddHours(-3), _time.GetUtcNow().AddDays(30), _jmRoot.Credentials);
        Assert.Contains("older", await registry.AddSignedEntryAsync(stale), StringComparison.Ordinal);
        Assert.Equal([rotated.PublicJwk.Kid], registry.KeysFor("node:JM").Select(k => k.KeyId));
    }

    [Fact]
    public async Task A_revoked_key_is_never_trusted_again_and_only_the_country_can_revoke_it()
    {
        var registry = await RegistryAsync();
        var byOperator = TrustEntryIssuer.Revoke(FederationProtocol.OperatorAuthority, "node:JM", "JM", [_jmNode.PublicJwk.Kid], _time.GetUtcNow(), _operatorRoot.Credentials);
        Assert.NotNull(await registry.AddSignedRevocationAsync(byOperator));
        Assert.Single(registry.KeysFor("node:JM"));

        var bySa = TrustEntryIssuer.Revoke("JM", "node:JM", "JM", [_jmNode.PublicJwk.Kid], _time.GetUtcNow(), _jmRoot.Credentials);
        Assert.Null(await registry.AddSignedRevocationAsync(bySa));
        Assert.Empty(registry.KeysFor("node:JM"));

        // A later entry that still carries the revoked key does not bring it back.
        _time.Advance(TimeSpan.FromMinutes(10));
        var replacement = Party.Create("jm-node-key-3");
        Assert.Null(await registry.AddSignedEntryAsync(TrustEntryIssuer.Sign("JM", "node:JM", "JM", [_jmNode.PublicJwk, replacement.PublicJwk], _time.GetUtcNow().AddMinutes(-1), _time.GetUtcNow().AddDays(30), _jmRoot.Credentials)));
        Assert.Equal([replacement.PublicJwk.Kid], registry.KeysFor("node:JM").Select(k => k.KeyId));
        Assert.Throws<ArgumentException>(() => TrustEntryIssuer.Revoke("JM", "node:JM", "JM", [], _time.GetUtcNow(), _jmRoot.Credentials));
    }

    [Fact]
    public async Task A_bundle_applies_revocations_before_entries()
    {
        var bundle = new TrustBundle(
            [new TrustBundle.Root("JM", [JsonSerializer.SerializeToElement(JsonWebKeyConverter.ConvertFromRSASecurityKey(_jmRoot.PublicKey))])],
            [Entry(_jmRoot, "JM", "node:JM", "JM", _jmNode)],
            [TrustEntryIssuer.Revoke("JM", "node:JM", "JM", [_jmNode.PublicJwk.Kid], _time.GetUtcNow(), _jmRoot.Credentials)]);
        var registry = new TrustRegistry(_time);
        Assert.Empty(await TrustBundle.Parse(bundle.ToJson()).LoadIntoAsync(registry));
        Assert.Empty(registry.KeysFor("node:JM"));
        Assert.Null(TrustBundle.Parse("""{"roots":[],"entries":[]}""").Revocations);
    }

    [Fact]
    public async Task With_roots_pinned_locally_a_bundle_cannot_substitute_a_country_root()
    {
        var registry = new TrustRegistry(_time);
        registry.PinRoot("JM", [_jmRoot.PublicKey]);
        var forged = Party.Create("forged-jm-root");
        var bundle = new TrustBundle(
            [new TrustBundle.Root("JM", [JsonSerializer.SerializeToElement(JsonWebKeyConverter.ConvertFromRSASecurityKey(forged.PublicKey))])],
            [Entry(forged, "JM", "node:JM", "JM", Party.Create("attacker-node"))]);
        var problems = await bundle.LoadIntoAsync(registry, pinRoots: false);
        Assert.Single(problems);
        Assert.Empty(registry.KeysFor("node:JM"));
    }

    private sealed record Party(RsaSecurityKey PublicKey, JsonWebKey PublicJwk, SigningCredentials Credentials)
    {
        public static Party Create(string name)
        {
            var rsa = RSA.Create(3072);
            var publicKey = new RsaSecurityKey(rsa.ExportParameters(false));
            var publicJwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(publicKey);
            var kid = $"{name}-{Base64UrlEncoder.Encode(publicJwk.ComputeJwkThumbprint())}";
            publicKey.KeyId = kid;
            publicJwk.Kid = kid;
            publicJwk.Alg = SecurityAlgorithms.RsaSha256;
            var privateKey = new RsaSecurityKey(rsa) { KeyId = kid };
            return new Party(publicKey, publicJwk, new SigningCredentials(privateKey, SecurityAlgorithms.RsaSha256));
        }
    }
}
