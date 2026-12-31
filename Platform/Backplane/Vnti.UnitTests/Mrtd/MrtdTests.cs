using System.Security.Cryptography;
using Vnti.Mrtd;
using Vnti.Mrtd.Simulation;

namespace Vnti.UnitTests.Mrtd;

public sealed class MrtdTests
{
    // ICAO Doc 9303 Part 11, appendix D worked example (specimen data, not a real person).
    private static readonly MrzKey SpecimenKey = new("L898902C<", new DateOnly(1969, 8, 6), new DateOnly(1994, 6, 23));

    [Fact]
    public void Mrz_information_and_bac_keys_match_the_doc_9303_worked_example()
    {
        Assert.Equal("L898902C<369080619406236", SpecimenKey.Information());
        var seed = Primitives.Sha1(System.Text.Encoding.ASCII.GetBytes(SpecimenKey.Information()))[..16];
        Assert.Equal("239AB9CB282DAF66231DC5A4DF6BFBAE", Convert.ToHexString(seed));

        // The example prints parity-adjusted DES keys; DES ignores the parity bit, so compare without it.
        Assert.Equal(ParityFree("AB94FDECF2674FDFB9B391F85D7F76F2"), ParityFree(Primitives.DeriveKey(seed, Primitives.EncCounter, SmCipher.TripleDes)));
        Assert.Equal(ParityFree("7962D9ECE03D1ACD4C76089DCE131543"), ParityFree(Primitives.DeriveKey(seed, Primitives.MacCounter, SmCipher.TripleDes)));
    }

    [Fact]
    public void Secure_messaging_wraps_select_ef_com_as_in_the_doc_9303_worked_example()
    {
        var sm = new SecureMessaging(
            SmCipher.TripleDes,
            Convert.FromHexString("979EC13B1CBFE9DCD01AB0FED307EAE5"),
            Convert.FromHexString("F1CB1F1FB5ADF208806B89DC579DC1F8"),
            Convert.FromHexString("887022120C06C226"));
        var wrapped = sm.WrapCommand(new CommandApdu(0x00, 0xA4, 0x02, 0x0C, [0x01, 0x1E]));
        Assert.Equal("0CA4020C158709016375432908C044F68E08BF8B92D635FF24F800", Convert.ToHexString(wrapped.Encode()));
    }

    [Theory]
    [InlineData("", "BB1D6929E95937287FA37D129B756746")]
    [InlineData("6BC1BEE22E409F96E93D7E117393172A", "070A16B46B4D4144F79BDD9DD04A287C")]
    public void Aes_cmac_matches_rfc_4493(string message, string tag)
    {
        Assert.Equal(tag, Convert.ToHexString(Primitives.AesCmac(Convert.FromHexString("2B7E151628AED2A6ABF7158809CF4F3C"), Convert.FromHexString(message))));
    }

    [Fact]
    public void Standardized_curves_match_openssl_and_have_valid_generators()
    {
        var checkedAny = false;
        foreach (var (id, curve) in StandardizedCurves.All)
        {
            Assert.True(curve.IsOnCurve(curve.G), $"generator of parameter {id} is not on the curve");
            ECParameters explicitParameters;
            try
            {
                using var ecdh = ECDiffieHellman.Create(ECCurve.CreateFromFriendlyName(curve.OpenSslName));
                explicitParameters = ecdh.ExportExplicitParameters(false);
            }
            catch (Exception e) when (e is PlatformNotSupportedException or CryptographicException)
            {
                continue;
            }

            Assert.Equal(curve.Fixed(curve.P), explicitParameters.Curve.Prime);
            Assert.Equal(curve.Fixed(curve.A), explicitParameters.Curve.A);
            Assert.Equal(curve.Fixed(curve.B), explicitParameters.Curve.B);
            Assert.Equal(curve.Fixed(curve.G.X), explicitParameters.Curve.G.X);
            Assert.Equal(curve.Fixed(curve.G.Y), explicitParameters.Curve.G.Y);
            Assert.Equal(curve.N, new System.Numerics.BigInteger(explicitParameters.Curve.Order, isUnsigned: true, isBigEndian: true));
            checkedAny = true;
        }

        Assert.True(checkedAny);
        var p256 = StandardizedCurves.For(12)!;
        Assert.True(p256.Multiply(p256.N, p256.G).IsInfinity);
    }

    [Fact]
    public void Ec_arithmetic_agrees_with_the_platform_ecdh()
    {
        var curve = StandardizedCurves.For(12)!;
        using var platform = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var p = platform.ExportParameters(true);
        var d = new System.Numerics.BigInteger(p.D, isUnsigned: true, isBigEndian: true);
        var q = curve.Multiply(d, curve.G);
        Assert.Equal(p.Q.X, curve.Fixed(q.X));
        Assert.Equal(p.Q.Y, curve.Fixed(q.Y));
    }

    [Fact]
    public void Td1_mrz_of_the_doc_9303_identity_card_specimen_parses_with_valid_check_digits()
    {
        // ICAO Doc 9303 Part 5 TD1 specimen (not a real person).
        const string td1 = "I<UTOD231458907<<<<<<<<<<<<<<<\n7408122F1204159UTO<<<<<<<<<<<6\nERIKSSON<<ANNA<MARIA<<<<<<<<<<";
        var data = Mrz.Parse(td1, new DateOnly(2026, 12, 15));

        Assert.NotNull(data);
        Assert.True(data.CheckDigitsValid);
        Assert.Equal("I", data.DocumentCode);
        Assert.Equal("D23145890", data.DocumentNumber);
        Assert.Equal("UTO", data.Nationality);
        Assert.Equal("ERIKSSON", data.Surname);
        Assert.Equal("ANNA MARIA", data.GivenNames);
        Assert.Equal(new DateOnly(1974, 8, 12), data.DateOfBirth);
        Assert.Equal(new DateOnly(2012, 4, 15), data.DateOfExpiry);

        var tampered = td1.Replace("D23145890", "D23145891", StringComparison.Ordinal);
        Assert.False(Mrz.Parse(tampered, new DateOnly(2026, 12, 15))!.CheckDigitsValid);
    }

    [Fact]
    public void Td3_mrz_of_the_specimen_parses_with_valid_check_digits()
    {
        var data = Mrz.ParseTd3("P<UTOERIKSSON<<ANNA<MARIA<<<<<<<<<<<<<<<<<<<\nL898902C36UTO7408122F1204159ZE184226B<<<<<10", new DateOnly(2026, 12, 15));
        Assert.NotNull(data);
        Assert.True(data.CheckDigitsValid);
        Assert.Equal("ERIKSSON", data.Surname);
        Assert.Equal("ANNA MARIA", data.GivenNames);
        Assert.Equal("L898902C3", data.DocumentNumber);
        Assert.Equal(new DateOnly(1974, 8, 12), data.DateOfBirth);
        Assert.Equal(new DateOnly(2012, 4, 15), data.DateOfExpiry);
        Assert.Null(Mrz.ParseTd3("not an mrz", new DateOnly(2026, 12, 15)));
    }

    public static TheoryData<string, string?, int> Accesses => new()
    {
        { "bac", null, 0 },
        { "pace-aes128-brainpool256", PaceProtocols.EcdhGmAes128, 13 },
        { "pace-3des-p256", PaceProtocols.EcdhGm3Des, 12 },
        { "pace-aes256-p384", PaceProtocols.EcdhGmAes256, 15 },
        { "pace-aes192-p521", PaceProtocols.EcdhGmAes192, 18 },
    };

    [Theory]
    [MemberData(nameof(Accesses))]
    public async Task Reader_reads_a_simulated_chip_over_every_supported_access(string name, string? protocol, int parameterId)
    {
        var (key, lds) = SyntheticLds(faceBytes: name == "bac" ? 40_000 : 1_000);
        var chip = new SimulatedPassportChip(key, lds, new SimulatedAccess(Bac: true, protocol, parameterId));
        var result = await new PassportReader(chip).ReadAsync(key, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(protocol is null ? ChipAccessProtocol.Bac : ChipAccessProtocol.Pace, result.Protocol);
        Assert.Equal(lds[LdsFiles.Dg1], result.Dg1);
        Assert.Equal(lds[LdsFiles.Sod], result.Sod);
        Assert.Equal(lds[LdsFiles.Dg2], result.Dg2);
        Assert.Equal("SPECIMEN", result.Mrz!.Surname);
        Assert.Equal("image/jpeg", Lds.Dg2Face(result.Dg2!)!.Value.MediaType);
    }

    [Fact]
    public async Task A_wrong_mrz_is_refused_by_pace_and_by_the_bac_fallback()
    {
        var (key, lds) = SyntheticLds(1_000);
        var chip = new SimulatedPassportChip(key, lds);
        var wrong = new MrzKey(key.DocumentNumber, key.DateOfBirth.AddDays(1), key.DateOfExpiry);
        var refused = await Assert.ThrowsAsync<ChipException>(() => new PassportReader(chip).ReadAsync(wrong, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(ChipRefusal.Details, refused.Refusal);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "pace")]
    public async Task Wrong_details_are_told_apart_from_a_lost_contact(bool bac, string? only)
    {
        var (key, lds) = SyntheticLds(1_000);
        var chip = new SimulatedPassportChip(key, lds, only is null ? new SimulatedAccess(Bac: bac, null, 0) : new SimulatedAccess(Bac: bac));
        var wrong = new MrzKey(key.DocumentNumber, key.DateOfBirth, key.DateOfExpiry.AddDays(1));
        var refused = await Assert.ThrowsAsync<ChipException>(() => new PassportReader(chip).ReadAsync(wrong, cancellationToken: TestContext.Current.CancellationToken));
        var attempt = new ChipAttempt();
        attempt.Reached(ChipReadPhase.Open);
        Assert.Equal(ChipProblem.Details, attempt.Problem(refused));
        Assert.Equal(ChipProblem.DetailsOrContact, attempt.Problem());
    }

    [Fact]
    public void A_chip_that_was_found_is_never_reported_as_not_found()
    {
        var attempt = new ChipAttempt();
        Assert.Equal(ChipProblem.NotFound, attempt.Problem());
        attempt.Reached(ChipReadPhase.Read);
        // The contact broke and the read started again: the chip had opened, so the details are right.
        attempt.Reached(ChipReadPhase.Open);
        Assert.Equal(ChipProblem.ContactLost, attempt.Problem(new ChipException("the response checksum is wrong")));
        Assert.Equal(ChipProblem.NotPassport, new ChipAttempt().Problem(new ChipException("not a passport") { Refusal = ChipRefusal.NotPassport }));
    }

    [Fact]
    public async Task Pace_only_chip_cannot_be_read_with_bac()
    {
        var (key, lds) = SyntheticLds(1_000);
        var chip = new SimulatedPassportChip(key, lds, new SimulatedAccess(Bac: false));
        var result = await new PassportReader(chip).ReadAsync(key, new ChipReadOptions(ReadFace: false), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(ChipAccessProtocol.Pace, result.Protocol);
        Assert.Null(result.Dg2);
    }

    internal static (MrzKey Key, Dictionary<ushort, byte[]> Lds) SyntheticLds(int faceBytes)
    {
        const string Mrz = "P<UTOSPECIMEN<<TEST<<<<<<<<<<<<<<<<<<<<<<<<<"
            + "X123456785UTO9001011M3012316<<<<<<<<<<<<<<08";
        var dg1 = Lds.EncodeDg1(Mrz);
        var face = new byte[faceBytes];
        RandomNumberGenerator.Fill(face);
        face[0] = 0xFF;
        face[1] = 0xD8;
        face[2] = 0xFF;
        var dg2 = Tlv.Wrap(0x75, Tlv.Wrap(0x7F61, Tlv.Wrap(0x7F60, Tlv.Wrap(0x5F2E, [.. "FAC\0"u8, .. new byte[10], .. face]))));
        var sod = Tlv.Wrap(0x77, RandomNumberGenerator.GetBytes(1_500));
        var com = Tlv.Wrap(0x60, [.. Tlv.Wrap(0x5F01, "0107"u8), .. Tlv.Wrap(0x5C, [0x61, 0x75])]);
        var parsed = global::Vnti.Mrtd.Mrz.ParseTd3(Mrz, new DateOnly(2026, 12, 15))!;
        return (parsed.Key(), new Dictionary<ushort, byte[]> { [LdsFiles.Com] = com, [LdsFiles.Dg1] = dg1, [LdsFiles.Dg2] = dg2, [LdsFiles.Sod] = sod });
    }

    private static string ParityFree(string hex) => ParityFree(Convert.FromHexString(hex));

    private static string ParityFree(byte[] key) => Convert.ToHexString(key.Select(b => (byte)(b & 0xFE)).ToArray());

    [Fact]
    public async Task The_progress_of_a_read_only_grows_and_names_what_the_phone_does()
    {
        var steps = new Steps();
        var (key, lds) = SyntheticLds(faceBytes: 40_000);
        await new PassportReader(new SimulatedPassportChip(key, lds)).ReadAsync(key, new ChipReadOptions(), steps, TestContext.Current.CancellationToken);
        Assert.Equal(ChipReadPhase.Open, steps.Seen[0].Phase);
        Assert.Contains(steps.Seen, p => p.Phase == ChipReadPhase.Read);
        steps.Seen.Add(new(ChipReadProgress.Authenticity, 0, 0));
        Assert.Equal(ChipReadPhase.Check, steps.Seen[^1].Phase);
        Assert.Equal(steps.Seen.Select(p => p.Share).Order(), steps.Seen.Select(p => p.Share));
        Assert.All(steps.Seen, p => Assert.InRange(p.Share, 0, 1));
    }

    private sealed class Steps : IProgress<ChipReadProgress>
    {
        public List<ChipReadProgress> Seen { get; } = [];

        public void Report(ChipReadProgress value) => Seen.Add(value);
    }
}
