using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using Vnti.Federation;

namespace Vnti.UnitTests.Federation;

/// <summary>
/// Federation protocol spike: per-process signing, country-root trust entries, replay protection.
/// Synthetic deployments: hub, node:SA, node:AE. No real keys or data.
/// </summary>
public sealed class FederationEnvelopeTests
{
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));
    private static readonly Party _operatorRoot = Party.Create("operator-root");
    private static readonly Party _saRoot = Party.Create("sa-root");
    private static readonly Party _aeRoot = Party.Create("ae-root");
    private static readonly Party _saHome = Party.Create("sa-home-key");
    private static readonly Party _saNode = Party.Create("sa-node-key");
    private static readonly Party _aeNode = Party.Create("ae-node-key");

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
        registry.PinRoot("SA", [_saRoot.PublicKey]);
        registry.PinRoot("AE", [_aeRoot.PublicKey]);
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_saRoot, "SA", FederationProtocol.HomeDeploymentId("SA"), "SA", _saHome)));
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_saRoot, "SA", "node:SA", "SA", _saNode)));
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_aeRoot, "AE", "node:AE", "AE", _aeNode)));
        return registry;
    }

    private EnvelopeSigner HomeSigner(Party? key = null) => new(FederationProtocol.HomeDeploymentId("SA"), (key ?? _saHome).Credentials, _time);

    private async Task<EnvelopeVerifier> SaVerifierAsync() =>
        new("node:SA", await RegistryAsync(), new InMemoryReplayCache(_time), _time);

    [Fact]
    public async Task Home_service_to_node_message_verifies_and_round_trips_the_payload()
    {
        var verifier = await SaVerifierAsync();
        var result = await verifier.VerifyAsync(HomeSigner().Sign("node:SA", Message));

        Assert.True(result.IsValid, result.Detail);
        Assert.Equal("home:SA", result.Message!.Sender);
        Assert.Equal("Application.SubmissionPackage", result.Message.Message.MessageType);
        Assert.Equal("SYNTHETIC", result.Message.Message.Payload.GetProperty("fields").GetProperty("givenName").GetString());
    }

    [Fact]
    public async Task Tampered_payload_fails_the_signature()
    {
        var envelope = HomeSigner().Sign("node:SA", Message);
        var parts = envelope.Split('.');
        var payload = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(parts[1])).Replace("SYNTHETIC", "TAMPERED", StringComparison.Ordinal);
        var tampered = $"{parts[0]}.{Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(payload))}.{parts[2]}";

        var result = await (await SaVerifierAsync()).VerifyAsync(tampered);
        Assert.Equal(EnvelopeRejection.BadSignature, result.Rejection);
    }

    [Fact]
    public async Task Message_for_another_node_is_rejected()
    {
        var result = await (await SaVerifierAsync()).VerifyAsync(HomeSigner().Sign("node:AE", Message));
        Assert.Equal(EnvelopeRejection.WrongRecipient, result.Rejection);
    }

    [Fact]
    public async Task Replayed_message_is_rejected()
    {
        var verifier = await SaVerifierAsync();
        var envelope = HomeSigner().Sign("node:SA", Message);
        Assert.True((await verifier.VerifyAsync(envelope)).IsValid);
        Assert.Equal(EnvelopeRejection.Replayed, (await verifier.VerifyAsync(envelope)).Rejection);
    }

    [Fact]
    public async Task Expired_message_is_rejected()
    {
        var verifier = await SaVerifierAsync();
        var envelope = HomeSigner().Sign("node:SA", Message, TimeSpan.FromMinutes(1));
        _time.Advance(TimeSpan.FromMinutes(1) + FederationProtocol.ClockSkew + TimeSpan.FromSeconds(1));
        Assert.Equal(EnvelopeRejection.Expired, (await verifier.VerifyAsync(envelope)).Rejection);
    }

    [Fact]
    public async Task Lifetime_above_protocol_maximum_is_rejected()
    {
        var result = await (await SaVerifierAsync()).VerifyAsync(HomeSigner().Sign("node:SA", Message, TimeSpan.FromHours(1)));
        Assert.Equal(EnvelopeRejection.LifetimeTooLong, result.Rejection);
    }

    [Fact]
    public async Task Message_signed_with_a_key_not_in_the_senders_trust_entry_is_rejected()
    {
        // For example a shared gateway key, or a key the operator holds for a country.
        var result = await (await SaVerifierAsync()).VerifyAsync(HomeSigner(Party.Create("rogue")).Sign("node:SA", Message));
        Assert.Equal(EnvelopeRejection.BadSignature, result.Rejection);
    }

    [Fact]
    public async Task Unknown_sender_is_rejected()
    {
        var signer = new EnvelopeSigner("node:QA", Party.Create("qa").Credentials, _time);
        var result = await (await SaVerifierAsync()).VerifyAsync(signer.Sign("node:SA", Message));
        Assert.Equal(EnvelopeRejection.UnknownSender, result.Rejection);
    }

    [Fact]
    public async Task Node_can_send_to_another_countrys_home_service_with_its_own_key()
    {
        var verifier = new EnvelopeVerifier("home:SA", await RegistryAsync(), new InMemoryReplayCache(_time), _time);
        var signer = new EnvelopeSigner("node:AE", _aeNode.Credentials, _time);
        Assert.True((await verifier.VerifyAsync(signer.Sign("home:SA", Message))).IsValid);
    }

    [Fact]
    public async Task Only_the_countrys_own_root_can_publish_its_home_service()
    {
        // ADR-031: no operator-signed deployment remains; each home service is listed under its own country's root.
        var registry = await RegistryAsync();
        Assert.NotNull(await registry.AddSignedEntryAsync(Entry(_operatorRoot, FederationProtocol.OperatorAuthority, "home:SA", "SA", Party.Create("op"))));
        Assert.NotNull(await registry.AddSignedEntryAsync(Entry(_aeRoot, "AE", "home:SA", "SA", Party.Create("ae"))));
        Assert.Equal([_saHome.PublicKey.KeyId], registry.KeysFor("home:SA").Select(k => k.KeyId));
        Assert.Equal(["home:SA", "node:AE", "node:SA"], registry.Deployments());
    }

    [Fact]
    public async Task Operator_root_cannot_publish_or_replace_a_country_entry()
    {
        var registry = await RegistryAsync();
        var substitute = Party.Create("operator-substitute");
        var rejection = await registry.AddSignedEntryAsync(Entry(_operatorRoot, FederationProtocol.OperatorAuthority, "node:SA", "SA", substitute));
        Assert.NotNull(rejection);

        // The pinned SA entry still holds the SA node's own key only.
        Assert.Equal([_saNode.PublicKey.KeyId], registry.KeysFor("node:SA").Select(k => k.KeyId));
    }

    [Fact]
    public async Task One_country_root_cannot_sign_another_countrys_entry()
    {
        var registry = await RegistryAsync();
        Assert.NotNull(await registry.AddSignedEntryAsync(Entry(_aeRoot, "AE", "node:SA", "SA", Party.Create("x"))));
        Assert.NotNull(await registry.AddSignedEntryAsync(Entry(_aeRoot, "SA", "node:SA", "SA", Party.Create("y"))));
    }

    [Fact]
    public async Task Entry_without_a_pinned_root_is_rejected()
    {
        var registry = new TrustRegistry(_time);
        Assert.NotNull(await registry.AddSignedEntryAsync(Entry(_saRoot, "SA", "node:SA", "SA", _saNode)));
        Assert.Empty(registry.KeysFor("node:SA"));
    }

    [Fact]
    public void Trust_entries_refuse_private_keys()
    {
        var privateJwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(RSA.Create(3072)));
        Assert.Throws<ArgumentException>(() => TrustEntryIssuer.Sign("SA", "node:SA", "SA", [privateJwk], _time.GetUtcNow(), _time.GetUtcNow().AddDays(1), _saRoot.Credentials));
    }

    [Fact]
    public async Task A_newer_entry_rotates_keys_and_an_older_one_cannot_roll_back()
    {
        var registry = await RegistryAsync();
        var rotated = Party.Create("sa-node-key-2");
        _time.Advance(TimeSpan.FromHours(1));
        var overlap = TrustEntryIssuer.Sign("SA", "node:SA", "SA", [_saNode.PublicJwk, rotated.PublicJwk], _time.GetUtcNow().AddMinutes(-1), _time.GetUtcNow().AddDays(30), _saRoot.Credentials);
        Assert.Null(await registry.AddSignedEntryAsync(overlap));
        Assert.Equal(2, registry.KeysFor("node:SA").Count);

        _time.Advance(TimeSpan.FromHours(1));
        var newOnly = TrustEntryIssuer.Sign("SA", "node:SA", "SA", [rotated.PublicJwk], _time.GetUtcNow().AddMinutes(-1), _time.GetUtcNow().AddDays(30), _saRoot.Credentials);
        Assert.Null(await registry.AddSignedEntryAsync(newOnly));
        Assert.Equal([rotated.PublicJwk.Kid], registry.KeysFor("node:SA").Select(k => k.KeyId));

        var stale = TrustEntryIssuer.Sign("SA", "node:SA", "SA", [_saNode.PublicJwk], _time.GetUtcNow().AddHours(-3), _time.GetUtcNow().AddDays(30), _saRoot.Credentials);
        Assert.Contains("older", await registry.AddSignedEntryAsync(stale), StringComparison.Ordinal);
        Assert.Equal([rotated.PublicJwk.Kid], registry.KeysFor("node:SA").Select(k => k.KeyId));
    }

    [Fact]
    public async Task A_revoked_key_is_never_trusted_again_and_only_the_country_can_revoke_it()
    {
        var registry = await RegistryAsync();
        var byOperator = TrustEntryIssuer.Revoke(FederationProtocol.OperatorAuthority, "node:SA", "SA", [_saNode.PublicJwk.Kid], _time.GetUtcNow(), _operatorRoot.Credentials);
        Assert.NotNull(await registry.AddSignedRevocationAsync(byOperator));
        Assert.Single(registry.KeysFor("node:SA"));

        var bySa = TrustEntryIssuer.Revoke("SA", "node:SA", "SA", [_saNode.PublicJwk.Kid], _time.GetUtcNow(), _saRoot.Credentials);
        Assert.Null(await registry.AddSignedRevocationAsync(bySa));
        Assert.Empty(registry.KeysFor("node:SA"));

        // A later entry that still carries the revoked key does not bring it back.
        _time.Advance(TimeSpan.FromMinutes(10));
        var replacement = Party.Create("sa-node-key-3");
        Assert.Null(await registry.AddSignedEntryAsync(TrustEntryIssuer.Sign("SA", "node:SA", "SA", [_saNode.PublicJwk, replacement.PublicJwk], _time.GetUtcNow().AddMinutes(-1), _time.GetUtcNow().AddDays(30), _saRoot.Credentials)));
        Assert.Equal([replacement.PublicJwk.Kid], registry.KeysFor("node:SA").Select(k => k.KeyId));
        Assert.Throws<ArgumentException>(() => TrustEntryIssuer.Revoke("SA", "node:SA", "SA", [], _time.GetUtcNow(), _saRoot.Credentials));
    }

    [Fact]
    public async Task A_bundle_applies_revocations_before_entries()
    {
        var bundle = new TrustBundle(
            [new TrustBundle.Root("SA", [JsonSerializer.SerializeToElement(JsonWebKeyConverter.ConvertFromRSASecurityKey(_saRoot.PublicKey))])],
            [Entry(_saRoot, "SA", "node:SA", "SA", _saNode)],
            [TrustEntryIssuer.Revoke("SA", "node:SA", "SA", [_saNode.PublicJwk.Kid], _time.GetUtcNow(), _saRoot.Credentials)]);
        var registry = new TrustRegistry(_time);
        Assert.Empty(await TrustBundle.Parse(bundle.ToJson()).LoadIntoAsync(registry));
        Assert.Empty(registry.KeysFor("node:SA"));
        Assert.Null(TrustBundle.Parse("""{"roots":[],"entries":[]}""").Revocations);
    }

    [Fact]
    public async Task With_roots_pinned_locally_a_bundle_cannot_substitute_a_country_root()
    {
        var registry = new TrustRegistry(_time);
        registry.PinRoot("SA", [_saRoot.PublicKey]);
        var forged = Party.Create("forged-sa-root");
        var bundle = new TrustBundle(
            [new TrustBundle.Root("SA", [JsonSerializer.SerializeToElement(JsonWebKeyConverter.ConvertFromRSASecurityKey(forged.PublicKey))])],
            [Entry(forged, "SA", "node:SA", "SA", Party.Create("attacker-node"))]);
        var problems = await bundle.LoadIntoAsync(registry, pinRoots: false);
        Assert.Single(problems);
        Assert.Empty(registry.KeysFor("node:SA"));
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
