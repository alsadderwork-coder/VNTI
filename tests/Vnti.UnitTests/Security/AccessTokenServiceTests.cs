using System.Security.Cryptography;
using System.Text.Json;
using Vnti.Infrastructure.Security.Tokens;

namespace Vnti.UnitTests.Security;

public sealed class AccessTokenServiceTests
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero));

    private AccessTokenService Create(string issuer, out SigningKeyRing ring)
    {
        ring = SigningKeyRing.CreateEphemeral(Lifetime + TokenIssuerOptions.ClockSkew, _time);
        return new AccessTokenService(ring, new TokenIssuerOptions(issuer, "aud-" + issuer, Lifetime), _time);
    }

    [Fact]
    public async Task Issued_token_validates_with_its_own_issuer()
    {
        var service = Create("https://node-sa", out _);
        var identity = await service.ValidateAsync(service.Issue("officer-1", "SA", "officer", ["audit.read"]));
        Assert.NotNull(identity);
        Assert.Equal("SA", identity.FindFirst("ctry")?.Value);
        Assert.Contains(identity.FindAll("perm"), c => c.Value == "audit.read");
    }

    [Fact]
    public async Task Token_from_another_deployment_is_rejected_even_with_matching_claims()
    {
        var sa = Create("https://node-sa", out _);
        var ae = Create("https://node-ae", out _);
        Assert.Null(await sa.ValidateAsync(ae.Issue("officer-1", "SA", "officer", ["audit.read"])));
    }

    [Fact]
    public async Task Expired_token_is_rejected_after_clock_skew()
    {
        var service = Create("https://node-sa", out _);
        var token = service.Issue("officer-1", "SA", null, []);
        _time.Advance(Lifetime + TokenIssuerOptions.ClockSkew + TimeSpan.FromSeconds(1));
        Assert.Null(await service.ValidateAsync(token));
    }

    [Fact]
    public async Task Rotation_keeps_old_tokens_valid_until_they_expire_and_then_drops_the_old_key()
    {
        var service = Create("https://node-sa", out var ring);
        var oldKid = ring.ActiveKey.KeyId;
        var before = service.Issue("officer-1", "SA", null, []);

        var newKid = ring.Rotate(RSA.Create(3072));
        var after = service.Issue("officer-1", "SA", null, []);

        Assert.NotEqual(oldKid, newKid);
        Assert.NotNull(await service.ValidateAsync(before));
        Assert.NotNull(await service.ValidateAsync(after));
        Assert.Equal(2, service.GetJwks().Keys.Count);

        _time.Advance(Lifetime + TokenIssuerOptions.ClockSkew + TimeSpan.FromSeconds(1));
        Assert.Equal([newKid], service.GetJwks().Keys.Select(k => k.Kid));
    }

    [Fact]
    public void Jwks_has_public_parameters_only_and_rfc7638_key_ids()
    {
        var service = Create("https://node-sa", out var ring);
        var json = JsonSerializer.Serialize(service.GetJwks());
        using var document = JsonDocument.Parse(json);
        var key = document.RootElement.GetProperty("keys")[0];
        var names = key.EnumerateObject().Select(p => p.Name).Order().ToArray();
        Assert.Equal(["alg", "e", "kid", "kty", "n", "use"], names);
        Assert.Equal(ring.ActiveKey.KeyId, key.GetProperty("kid").GetString());
        Assert.Equal(service.GetJwks().Keys[0].ToJsonWebKey().Kid,
            Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Encode(service.GetJwks().Keys[0].ToJsonWebKey().ComputeJwkThumbprint()));
    }

    [Fact]
    public void Keys_shorter_than_3072_bits_are_refused() =>
        Assert.Throws<ArgumentException>(() => new SigningKeyRing(RSA.Create(2048), Lifetime, _time));
}
