using System.Numerics;
using System.Security.Cryptography;
using Vnti.Mrtd;
using Vnti.Mrtd.Simulation;

namespace Vnti.UnitTests.Mrtd;

/// <summary>
/// ADR-063 (walkthrough item 7): the home service is the terminal for Active and Chip Authentication; the phone relays.
/// A chip whose files were copied onto another chip (other private keys) fails both.
/// </summary>
public sealed class ChipAuthenticityTests
{
    [Theory]
    [InlineData(ChipAuthenticity.CaEcdhAes128)]
    [InlineData(ChipAuthenticity.CaEcdh3Des)]
    [InlineData(ChipAuthenticity.CaEcdhAes256)]
    public async Task The_server_verifies_active_and_chip_authentication_relayed_by_the_reader(string protocol)
    {
        var ct = TestContext.Current.CancellationToken;
        using var keys = new SimulatedChipKeys(chipAuthenticationProtocol: protocol);
        var (key, lds) = Lds(keys);
        var reader = new PassportReader(new SimulatedPassportChip(key, lds, chipKeys: keys));
        var read = await reader.ReadAsync(key, new ChipReadOptions(ReadFace: false), cancellationToken: ct);
        Assert.NotNull(read.Dg14);
        Assert.NotNull(read.Dg15);

        // Server: challenge and key agreement from DG14/DG15 alone.
        var infos = ChipSecurityInfos.FromDg14(read.Dg14);
        var option = Assert.Single(infos.ChipAuthentication);
        var (challenge, secret) = ChipAuthenticity.Prepare(option);
        var nonce = RandomNumberGenerator.GetBytes(ChipAuthenticity.ChallengeLength);

        var answer = await reader.AuthenticateAsync(nonce, challenge, ct);

        Assert.True(ChipAuthenticity.VerifyActiveAuthentication(ChipPublicKey.FromDg15(read.Dg15), infos.ActiveAuthenticationAlgorithm, nonce, answer.ActiveAuthenticationSignature, out var aa), aa);
        Assert.True(ChipAuthenticity.VerifyChipAuthentication(option.Cipher!.Value, secret, answer.ChipAuthenticationResponse!, out var ca), ca);
        Assert.False(ChipAuthenticity.VerifyActiveAuthentication(ChipPublicKey.FromDg15(read.Dg15), infos.ActiveAuthenticationAlgorithm, RandomNumberGenerator.GetBytes(8), answer.ActiveAuthenticationSignature, out _));
    }

    [Fact]
    public async Task A_copied_chip_fails_both_checks()
    {
        var ct = TestContext.Current.CancellationToken;
        using var genuine = new SimulatedChipKeys();
        using var other = new SimulatedChipKeys();
        var (key, lds) = Lds(genuine);

        // The clone carries the genuine DG14/DG15 (and SOD) but not the genuine private keys.
        var reader = new PassportReader(new SimulatedPassportChip(key, lds, chipKeys: other));
        var read = await reader.ReadAsync(key, new ChipReadOptions(ReadFace: false), cancellationToken: ct);
        var infos = ChipSecurityInfos.FromDg14(read.Dg14);
        var option = infos.ChipAuthentication[0];
        var (challenge, secret) = ChipAuthenticity.Prepare(option);
        var nonce = RandomNumberGenerator.GetBytes(8);
        var answer = await reader.AuthenticateAsync(nonce, challenge, ct);

        Assert.False(ChipAuthenticity.VerifyActiveAuthentication(ChipPublicKey.FromDg15(read.Dg15!), infos.ActiveAuthenticationAlgorithm, nonce, answer.ActiveAuthenticationSignature, out _));
        Assert.False(ChipAuthenticity.VerifyChipAuthentication(option.Cipher!.Value, secret, answer.ChipAuthenticationResponse!, out _));
    }

    [Fact]
    public void Rsa_active_authentication_follows_iso_9796_2_scheme_1()
    {
        using var rsa = RSA.Create(2048);
        var parameters = rsa.ExportParameters(includePrivateParameters: true);
        var key = ChipPublicKey.Parse(rsa.ExportSubjectPublicKeyInfo());
        var challenge = RandomNumberGenerator.GetBytes(8);

        // Signer side: 6A || M1 || SHA-256(M1 || challenge) || 34 CC, then m^d mod n.
        var k = parameters.Modulus!.Length;
        var m1 = RandomNumberGenerator.GetBytes(k - 1 - 32 - 2);
        byte[] representative = [0x6A, .. m1, .. SHA256.HashData([.. m1, .. challenge]), 0x34, 0xCC];
        var n = new BigInteger(parameters.Modulus, isUnsigned: true, isBigEndian: true);
        var d = new BigInteger(parameters.D!, isUnsigned: true, isBigEndian: true);
        var signature = BigInteger.ModPow(new BigInteger(representative, isUnsigned: true, isBigEndian: true), d, n).ToByteArray(isUnsigned: true, isBigEndian: true);

        Assert.True(ChipAuthenticity.VerifyActiveAuthentication(key, null, challenge, signature, out var detail), detail);
        Assert.Contains("SHA256", detail, StringComparison.Ordinal);
        Assert.False(ChipAuthenticity.VerifyActiveAuthentication(key, null, RandomNumberGenerator.GetBytes(8), signature, out _));
    }

    [Fact]
    public void Named_curve_keys_are_read_too()
    {
        using var ec = ECDsa.Create(ECCurve.NamedCurves.brainpoolP256r1);
        var key = ChipPublicKey.Parse(ec.ExportSubjectPublicKeyInfo());
        Assert.Equal("EC", key.Algorithm);
        Assert.Equal(256, key.Bits);
        var challenge = RandomNumberGenerator.GetBytes(8);
        var signature = ec.SignHash(SHA256.HashData(challenge));
        Assert.True(ChipAuthenticity.VerifyActiveAuthentication(key, "0.4.0.127.0.7.1.1.4.1.3", challenge, signature, out _));
        Assert.False(ChipAuthenticity.VerifyActiveAuthentication(key, null, challenge, signature, out _));
    }

    internal static (MrzKey Key, Dictionary<ushort, byte[]> Lds) Lds(SimulatedChipKeys keys)
    {
        var (key, lds) = MrtdTests.SyntheticLds(100);
        lds[LdsFiles.Com] = Tlv.Wrap(0x60, [.. Tlv.Wrap(0x5F01, "0107"u8), .. Tlv.Wrap(0x5C, [0x61, 0x75, 0x6E, 0x6F])]);
        lds[LdsFiles.ForDataGroup(14)] = keys.Dg14();
        lds[LdsFiles.ForDataGroup(15)] = keys.Dg15();
        return (key, lds);
    }
}
