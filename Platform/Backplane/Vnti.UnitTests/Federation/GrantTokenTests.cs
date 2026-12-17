using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;
using Vnti.Contracts.Federation;

namespace Vnti.UnitTests.Federation;

/// <summary>ADR-047: a grant token is signed by a country's node, counts in that country only, and ends after ten minutes.</summary>
public sealed class GrantTokenTests
{
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero));
    private readonly SigningCredentials _jmRoot = Key(), _ttRoot = Key(), _jmNode = Key(), _jmHome = Key(), _ttNode = Key();

    private static SigningCredentials Key() => new(new RsaSecurityKey(RSA.Create(2048)) { KeyId = Guid.NewGuid().ToString("N") }, SecurityAlgorithms.RsaSha256);

    private static JsonWebKey Public(SigningCredentials credentials)
    {
        var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(((RsaSecurityKey)credentials.Key).Rsa.ExportParameters(false)) { KeyId = credentials.Key.KeyId });
        jwk.Alg = SecurityAlgorithms.RsaSha256;
        return jwk;
    }

    private async Task<GrantTokenService> ServiceAsync(string deployment, SigningCredentials credentials)
    {
        var registry = new TrustRegistry(_time);
        registry.PinRoot("JM", [Public(_jmRoot)]);
        registry.PinRoot("TT", [Public(_ttRoot)]);
        foreach (var (root, country, id, key) in new[] { (_jmRoot, "JM", "node:JM", _jmNode), (_jmRoot, "JM", "home:JM", _jmHome), (_ttRoot, "TT", "node:TT", _ttNode) })
        {
            Assert.Null(await registry.AddSignedEntryAsync(TrustEntryIssuer.Sign(country, id, country, [Public(key)], _time.GetUtcNow().AddMinutes(-1), _time.GetUtcNow().AddDays(30), root)));
        }

        return new GrantTokenService(deployment, credentials, registry, _time);
    }

    [Fact]
    public async Task A_countrys_node_and_home_service_both_accept_the_nodes_token()
    {
        var token = (await ServiceAsync("node:JM", _jmNode)).Issue("ic-jm-1", "tt");
        foreach (var service in new[] { await ServiceAsync("node:JM", _jmNode), await ServiceAsync("home:JM", _jmHome) })
        {
            var (grant, problem) = await service.VerifyAsync(token);
            Assert.Null(problem);
            Assert.Equal(("ic-jm-1", "TT"), (grant!.ClientId, grant.MemberCountry));
        }
    }

    [Fact]
    public async Task Another_country_refuses_it()
    {
        var token = (await ServiceAsync("node:JM", _jmNode)).Issue("ic-jm-1", "TT");
        Assert.Null((await (await ServiceAsync("node:TT", _ttNode)).VerifyAsync(token)).Token);
    }

    [Fact]
    public async Task A_member_cannot_make_its_own()
    {
        var forged = (await ServiceAsync("node:JM", _ttNode)).Issue("ic-jm-1", "TT");
        Assert.Null((await (await ServiceAsync("node:JM", _jmNode)).VerifyAsync(forged)).Token);
    }

    [Fact]
    public async Task It_ends_after_its_lifetime()
    {
        var service = await ServiceAsync("node:JM", _jmNode);
        var token = service.Issue("ic-jm-1", "TT");
        _time.Advance(GrantTokenService.Lifetime + FederationProtocol.ClockSkew + TimeSpan.FromSeconds(1));
        var (grant, problem) = await service.VerifyAsync(token);
        Assert.Null(grant);
        Assert.Equal("the grant token has expired", problem);
    }

    [Fact]
    public async Task Only_a_node_issues_and_an_envelope_is_not_a_token()
    {
        var home = await ServiceAsync("home:JM", _jmHome);
        Assert.Throws<InvalidOperationException>(() => home.Issue("ic-jm-1", "TT"));
        var envelope = new EnvelopeSigner("node:JM", _jmNode, _time).Sign("home:JM", new FederationMessage("Any.v1", "any", "c-1", System.Text.Json.JsonSerializer.SerializeToElement(new { })));
        Assert.Null((await home.VerifyAsync(envelope)).Token);
    }
}
