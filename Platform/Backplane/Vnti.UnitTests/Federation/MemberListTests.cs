using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;
using Vnti.Federation;

namespace Vnti.UnitTests.Federation;

/// <summary>
/// ADR-032 B: each deployment publishes the member list it trusts; others pull it and load only what verifies
/// against the roots they pinned themselves. Synthetic keys only.
/// </summary>
public sealed class MemberListTests
{
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
    private static readonly Party _saRoot = Party.Create("sa-root");
    private static readonly Party _aeRoot = Party.Create("ae-root");
    private static readonly Party _qaRoot = Party.Create("qa-root");
    private static readonly Party _saNode = Party.Create("sa-node");
    private static readonly Party _aeNode = Party.Create("ae-node");
    private static readonly Party _aeHome = Party.Create("ae-home");
    private static readonly Party _qaNode = Party.Create("qa-node");

    private string Entry(Party root, string country, string deploymentId, Party key, TimeSpan? age = null) =>
        TrustEntryIssuer.Sign(country, deploymentId, country, [key.PublicJwk], _time.GetUtcNow() - (age ?? TimeSpan.FromMinutes(1)), _time.GetUtcNow().AddDays(30), root.Credentials);

    /// <summary>AE's node: trusts SA, AE and QA (it pinned all three roots) and holds their entries.</summary>
    private async Task<TrustRegistry> AeRegistryAsync()
    {
        var registry = new TrustRegistry(_time);
        registry.PinRoot("SA", [_saRoot.PublicKey]);
        registry.PinRoot("AE", [_aeRoot.PublicKey]);
        registry.PinRoot("QA", [_qaRoot.PublicKey]);
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_aeRoot, "AE", "node:AE", _aeNode)));
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_aeRoot, "AE", "home:AE", _aeHome)));
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_saRoot, "SA", "node:SA", _saNode)));
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_qaRoot, "QA", "node:QA", _qaNode)));
        return registry;
    }

    /// <summary>SA's node as it starts: its roots pinned (SA and AE, not QA) and only its own entry.</summary>
    private async Task<TrustRegistry> SaRegistryAsync()
    {
        var registry = new TrustRegistry(_time);
        registry.PinRoot("SA", [_saRoot.PublicKey]);
        registry.PinRoot("AE", [_aeRoot.PublicKey]);
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_saRoot, "SA", "node:SA", _saNode)));
        return registry;
    }

    [Fact]
    public async Task A_peer_list_adds_the_members_whose_root_is_pinned_here_and_only_those()
    {
        var list = new MemberListPublisher("node:AE", _aeNode.Credentials, await AeRegistryAsync(), _time).Publish();
        var sa = await SaRegistryAsync();

        var load = await MemberList.LoadAsync(list, "node:AE", sa, _time);

        Assert.True(load.Accepted, load.Rejection);
        Assert.Equal(["home:AE", "node:AE", "node:SA"], sa.Deployments());
        Assert.Contains(load.Problems, p => p.Contains("no pinned root for 'QA'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_list_not_signed_by_its_publisher_is_refused_whole()
    {
        var forged = new MemberListPublisher("node:AE", _qaNode.Credentials, await AeRegistryAsync(), _time).Publish();
        var sa = await SaRegistryAsync();

        var load = await MemberList.LoadAsync(forged, "node:AE", sa, _time);

        Assert.False(load.Accepted);
        // The publisher's own root-signed entry may load (it verifies on its own); nothing else from the list does.
        Assert.Equal(["node:AE", "node:SA"], sa.Deployments());
    }

    [Fact]
    public async Task A_list_presented_as_another_publishers_is_refused()
    {
        var list = new MemberListPublisher("node:AE", _aeNode.Credentials, await AeRegistryAsync(), _time).Publish();

        var load = await MemberList.LoadAsync(list, "home:AE", await SaRegistryAsync(), _time);

        Assert.False(load.Accepted);
    }

    [Fact]
    public async Task A_publisher_cannot_change_another_countrys_keys()
    {
        // AE publishes an entry for node:SA with a key of its own, signed by AE's root: SA's root alone may sign node:SA.
        var ae = await AeRegistryAsync();
        var sa = await SaRegistryAsync();
        var forgedEntry = TrustEntryIssuer.Sign("AE", "node:SA", "SA", [_aeNode.PublicJwk], _time.GetUtcNow(), _time.GetUtcNow().AddDays(30), _aeRoot.Credentials);
        Assert.NotNull(await ae.AddSignedEntryAsync(forgedEntry));

        var load = await MemberList.LoadAsync(new MemberListPublisher("node:AE", _aeNode.Credentials, ae, _time).Publish(), "node:AE", sa, _time);

        Assert.True(load.Accepted);
        Assert.Equal(_saNode.PublicKey.KeyId, Assert.Single(sa.KeysFor("node:SA")).KeyId);
    }

    [Fact]
    public async Task Two_different_entries_with_the_same_issue_time_are_a_conflict_and_the_first_stays()
    {
        var sa = await SaRegistryAsync();
        var issuedAt = _time.GetUtcNow().AddMinutes(-1);
        var first = TrustEntryIssuer.Sign("AE", "node:AE", "AE", [_aeNode.PublicJwk], issuedAt, _time.GetUtcNow().AddDays(30), _aeRoot.Credentials);
        var second = TrustEntryIssuer.Sign("AE", "node:AE", "AE", [_aeHome.PublicJwk], issuedAt, _time.GetUtcNow().AddDays(30), _aeRoot.Credentials);

        Assert.Null(await sa.AddSignedEntryAsync(first, "home:AE"));
        Assert.NotNull(await sa.AddSignedEntryAsync(second, "node:QA"));

        var conflict = Assert.Single(sa.Conflicts());
        Assert.Equal("node:AE", conflict.DeploymentId);
        Assert.Equal("node:QA", conflict.Source);
        Assert.Equal(_aeNode.PublicKey.KeyId, Assert.Single(sa.KeysFor("node:AE")).KeyId);
        Assert.Null(await sa.AddSignedEntryAsync(first, "home:AE"));
    }

    [Fact]
    public async Task Rotation_and_revocation_travel_through_the_lists()
    {
        var ae = await AeRegistryAsync();
        var sa = await SaRegistryAsync();
        Assert.True((await MemberList.LoadAsync(new MemberListPublisher("node:AE", _aeNode.Credentials, ae, _time).Publish(), "node:AE", sa, _time)).Accepted);
        var rotated = Party.Create("ae-home-2");
        Assert.Null(await ae.AddSignedEntryAsync(Entry(_aeRoot, "AE", "home:AE", rotated, TimeSpan.Zero)));
        Assert.Null(await ae.AddSignedRevocationAsync(TrustEntryIssuer.Revoke("AE", "home:AE", "AE", [_aeHome.PublicKey.KeyId!], _time.GetUtcNow(), _aeRoot.Credentials)));

        var load = await MemberList.LoadAsync(new MemberListPublisher("node:AE", _aeNode.Credentials, ae, _time).Publish(), "node:AE", sa, _time);

        Assert.True(load.Accepted, load.Rejection);
        Assert.Equal(rotated.PublicKey.KeyId, Assert.Single(sa.KeysFor("home:AE")).KeyId);
        Assert.Single(sa.SignedMaterial().Revocations);
    }

    [Fact]
    public async Task An_expired_list_is_refused()
    {
        var list = new MemberListPublisher("node:AE", _aeNode.Credentials, await AeRegistryAsync(), _time).Publish();
        _time.Advance(FederationProtocol.MemberListLifetime + TimeSpan.FromMinutes(1));

        Assert.False((await MemberList.LoadAsync(list, "node:AE", await SaRegistryAsync(), _time)).Accepted);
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
