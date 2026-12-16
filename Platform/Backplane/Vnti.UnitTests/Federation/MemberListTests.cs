using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;
using Vnti.Contracts.Federation;

namespace Vnti.UnitTests.Federation;

/// <summary>
/// ADR-032 B: each deployment publishes the member list it trusts; others pull it and load only what verifies
/// against the roots they pinned themselves. Synthetic keys only.
/// </summary>
public sealed class MemberListTests
{
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
    private static readonly Party _jmRoot = Party.Create("jm-root");
    private static readonly Party _ttRoot = Party.Create("tt-root");
    private static readonly Party _qaRoot = Party.Create("qa-root");
    private static readonly Party _jmNode = Party.Create("jm-node");
    private static readonly Party _ttNode = Party.Create("tt-node");
    private static readonly Party _ttHome = Party.Create("tt-home");
    private static readonly Party _qaNode = Party.Create("qa-node");

    private string Entry(Party root, string country, string deploymentId, Party key, TimeSpan? age = null) =>
        TrustEntryIssuer.Sign(country, deploymentId, country, [key.PublicJwk], _time.GetUtcNow() - (age ?? TimeSpan.FromMinutes(1)), _time.GetUtcNow().AddDays(30), root.Credentials);

    /// <summary>TT's node: trusts JM, TT and QA (it pinned all three roots) and holds their entries.</summary>
    private async Task<TrustRegistry> AeRegistryAsync()
    {
        var registry = new TrustRegistry(_time);
        registry.PinRoot("JM", [_jmRoot.PublicKey]);
        registry.PinRoot("TT", [_ttRoot.PublicKey]);
        registry.PinRoot("QA", [_qaRoot.PublicKey]);
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_ttRoot, "TT", "node:TT", _ttNode)));
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_ttRoot, "TT", "home:TT", _ttHome)));
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_jmRoot, "JM", "node:JM", _jmNode)));
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_qaRoot, "QA", "node:QA", _qaNode)));
        return registry;
    }

    /// <summary>JM's node as it starts: its roots pinned (JM and TT, not QA) and only its own entry.</summary>
    private async Task<TrustRegistry> SaRegistryAsync()
    {
        var registry = new TrustRegistry(_time);
        registry.PinRoot("JM", [_jmRoot.PublicKey]);
        registry.PinRoot("TT", [_ttRoot.PublicKey]);
        Assert.Null(await registry.AddSignedEntryAsync(Entry(_jmRoot, "JM", "node:JM", _jmNode)));
        return registry;
    }

    [Fact]
    public async Task A_peer_list_adds_the_members_whose_root_is_pinned_here_and_only_those()
    {
        var list = new MemberListPublisher("node:TT", _ttNode.Credentials, await AeRegistryAsync(), _time).Publish();
        var jm = await SaRegistryAsync();

        var load = await MemberList.LoadAsync(list, "node:TT", jm, _time);

        Assert.True(load.Accepted, load.Rejection);
        Assert.Equal(["home:TT", "node:JM", "node:TT"], jm.Deployments());
        Assert.Contains(load.Problems, p => p.Contains("no pinned root for 'QA'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_list_not_signed_by_its_publisher_is_refused_whole()
    {
        var forged = new MemberListPublisher("node:TT", _qaNode.Credentials, await AeRegistryAsync(), _time).Publish();
        var jm = await SaRegistryAsync();

        var load = await MemberList.LoadAsync(forged, "node:TT", jm, _time);

        Assert.False(load.Accepted);
        // The publisher's own root-signed entry may load (it verifies on its own); nothing else from the list does.
        Assert.Equal(["node:JM", "node:TT"], jm.Deployments());
    }

    [Fact]
    public async Task A_list_presented_as_another_publishers_is_refused()
    {
        var list = new MemberListPublisher("node:TT", _ttNode.Credentials, await AeRegistryAsync(), _time).Publish();

        var load = await MemberList.LoadAsync(list, "home:TT", await SaRegistryAsync(), _time);

        Assert.False(load.Accepted);
    }

    [Fact]
    public async Task A_publisher_cannot_change_another_countrys_keys()
    {
        // TT publishes an entry for node:JM with a key of its own, signed by TT's root: JM's root alone may sign node:JM.
        var tt = await AeRegistryAsync();
        var jm = await SaRegistryAsync();
        var forgedEntry = TrustEntryIssuer.Sign("TT", "node:JM", "JM", [_ttNode.PublicJwk], _time.GetUtcNow(), _time.GetUtcNow().AddDays(30), _ttRoot.Credentials);
        Assert.NotNull(await tt.AddSignedEntryAsync(forgedEntry));

        var load = await MemberList.LoadAsync(new MemberListPublisher("node:TT", _ttNode.Credentials, tt, _time).Publish(), "node:TT", jm, _time);

        Assert.True(load.Accepted);
        Assert.Equal(_jmNode.PublicKey.KeyId, Assert.Single(jm.KeysFor("node:JM")).KeyId);
    }

    [Fact]
    public async Task Two_different_entries_with_the_same_issue_time_are_a_conflict_and_the_first_stays()
    {
        var jm = await SaRegistryAsync();
        var issuedAt = _time.GetUtcNow().AddMinutes(-1);
        var first = TrustEntryIssuer.Sign("TT", "node:TT", "TT", [_ttNode.PublicJwk], issuedAt, _time.GetUtcNow().AddDays(30), _ttRoot.Credentials);
        var second = TrustEntryIssuer.Sign("TT", "node:TT", "TT", [_ttHome.PublicJwk], issuedAt, _time.GetUtcNow().AddDays(30), _ttRoot.Credentials);

        Assert.Null(await jm.AddSignedEntryAsync(first, "home:TT"));
        Assert.NotNull(await jm.AddSignedEntryAsync(second, "node:QA"));

        var conflict = Assert.Single(jm.Conflicts());
        Assert.Equal("node:TT", conflict.DeploymentId);
        Assert.Equal("node:QA", conflict.Source);
        Assert.Equal(_ttNode.PublicKey.KeyId, Assert.Single(jm.KeysFor("node:TT")).KeyId);
        Assert.Null(await jm.AddSignedEntryAsync(first, "home:TT"));
    }

    [Fact]
    public async Task Rotation_and_revocation_travel_through_the_lists()
    {
        var tt = await AeRegistryAsync();
        var jm = await SaRegistryAsync();
        Assert.True((await MemberList.LoadAsync(new MemberListPublisher("node:TT", _ttNode.Credentials, tt, _time).Publish(), "node:TT", jm, _time)).Accepted);
        var rotated = Party.Create("tt-home-2");
        Assert.Null(await tt.AddSignedEntryAsync(Entry(_ttRoot, "TT", "home:TT", rotated, TimeSpan.Zero)));
        Assert.Null(await tt.AddSignedRevocationAsync(TrustEntryIssuer.Revoke("TT", "home:TT", "TT", [_ttHome.PublicKey.KeyId!], _time.GetUtcNow(), _ttRoot.Credentials)));

        var load = await MemberList.LoadAsync(new MemberListPublisher("node:TT", _ttNode.Credentials, tt, _time).Publish(), "node:TT", jm, _time);

        Assert.True(load.Accepted, load.Rejection);
        Assert.Equal(rotated.PublicKey.KeyId, Assert.Single(jm.KeysFor("home:TT")).KeyId);
        Assert.Single(jm.SignedMaterial().Revocations);
    }

    [Fact]
    public async Task An_expired_list_is_refused()
    {
        var list = new MemberListPublisher("node:TT", _ttNode.Credentials, await AeRegistryAsync(), _time).Publish();
        _time.Advance(FederationProtocol.MemberListLifetime + TimeSpan.FromMinutes(1));

        Assert.False((await MemberList.LoadAsync(list, "node:TT", await SaRegistryAsync(), _time)).Accepted);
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
