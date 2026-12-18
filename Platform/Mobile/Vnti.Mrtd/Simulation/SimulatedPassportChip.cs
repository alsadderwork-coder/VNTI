using System.Numerics;
using System.Security.Cryptography;

namespace Vnti.Mrtd.Simulation;

/// <summary>How the simulated chip lets a reader in.</summary>
public sealed record SimulatedAccess(bool Bac = true, string? PaceProtocol = PaceProtocols.EcdhGmAes128, int PaceParameterId = 13);

/// <summary>
/// A software ePassport chip: the card side of BAC, PACE (ECDH generic mapping) and secure messaging over a
/// set of LDS files, for tests and for emulators without NFC. It holds synthetic data only. It answers
/// the commands the reader sends and nothing more; it is not a conformance test tool.
/// </summary>
public sealed class SimulatedPassportChip : IChipTransport
{
    private readonly Dictionary<ushort, byte[]> files;
    private readonly MrzKey key;
    private readonly SimulatedAccess access;
    private SecureMessaging? sm;
    private ushort? selected;
    private bool applicationSelected;
    private byte[]? bacChallenge;
    private PaceState? pace;
    private readonly SimulatedChipKeys? chipKeys;
    private bool chipAuthenticationPending;
    private SecureMessaging? nextSm;

    /// <param name="chipKeys">Keys behind DG14 and DG15 for Active and Chip Authentication (ADR-063); the files must be in <paramref name="lds"/>.</param>
    public SimulatedPassportChip(MrzKey key, IReadOnlyDictionary<ushort, byte[]> lds, SimulatedAccess? access = null, SimulatedChipKeys? chipKeys = null)
    {
        this.key = key;
        this.chipKeys = chipKeys;
        this.access = access ?? new SimulatedAccess();
        files = lds.ToDictionary(f => f.Key, f => f.Value);
        if (this.access.PaceProtocol is { } protocol)
        {
            files[LdsFiles.CardAccess] = PaceProtocols.EncodeCardAccess([new PaceInfo(protocol, 2, this.access.PaceParameterId)]);
        }
    }

    /// <summary>Number of commands answered, for tests.</summary>
    public int Commands { get; private set; }

    public Task<byte[]> TransceiveAsync(byte[] command, CancellationToken cancellationToken)
    {
        Commands++;
        var apdu = CommandApdu.Decode(command);
        if (sm is not null)
        {
            if ((apdu.Cla & 0x0C) != 0x0C)
            {
                Reset();
                return Task.FromResult(new ResponseApdu([], 0x6987).Encode());
            }

            CommandApdu plain;
            try
            {
                plain = sm.UnwrapCommand(apdu);
            }
            catch (ChipException)
            {
                Reset();
                return Task.FromResult(new ResponseApdu([], 0x6988).Encode());
            }

            var wrapped = sm.WrapResponse(Handle(plain), plain.Ins).Encode();
            if (nextSm is not null)
            {
                // Chip Authentication: the answer to GENERAL AUTHENTICATE goes under the old keys, then the new keys apply.
                sm = nextSm;
                nextSm = null;
            }

            return Task.FromResult(wrapped);
        }

        return Task.FromResult(Handle(apdu).Encode());
    }

    private void Reset()
    {
        sm = null;
        pace = null;
        bacChallenge = null;
        selected = null;
        applicationSelected = false;
        chipAuthenticationPending = false;
        nextSm = null;
    }

    private ResponseApdu Handle(CommandApdu c) => c.Ins switch
    {
        0xA4 => Select(c),
        0xB0 => ReadBinary(c),
        0xB1 => ReadBinaryOdd(c),
        0x84 => GetChallenge(c),
        0x82 => ExternalAuthenticate(c),
        0x22 => ManageSecurityEnvironment(c),
        0x86 => chipAuthenticationPending ? ChipAuthenticate(c) : GeneralAuthenticate(c),
        0x88 => InternalAuthenticate(c),
        _ => Status(0x6D00),
    };

    private ResponseApdu Select(CommandApdu c)
    {
        if (c.P1 == 0x04)
        {
            applicationSelected = c.Data is not null && c.Data.AsSpan().SequenceEqual(LdsFiles.ApplicationId);
            selected = null;
            return Status(applicationSelected ? (ushort)0x9000 : (ushort)0x6A82);
        }

        if (c.P1 == 0x02 && c.Data is { Length: 2 })
        {
            var fid = (ushort)((c.Data[0] << 8) | c.Data[1]);
            if (!applicationSelected || !files.ContainsKey(fid))
            {
                return Status(0x6A82);
            }

            if (sm is null)
            {
                return Status(0x6982);
            }

            selected = fid;
            return Status(0x9000);
        }

        return Status(0x6A86);
    }

    private ResponseApdu ReadBinary(CommandApdu c)
    {
        int offset;
        ushort? fid = selected;
        if ((c.P1 & 0x80) != 0)
        {
            fid = (ushort)(0x0100 | (c.P1 & 0x1F));
            offset = c.P2;
            if (fid != LdsFiles.CardAccess && sm is null)
            {
                return Status(0x6982);
            }

            selected = fid;
        }
        else
        {
            offset = (c.P1 << 8) | c.P2;
        }

        if (fid is null || !files.TryGetValue(fid.Value, out var content))
        {
            return Status(0x6A82);
        }

        if (offset >= content.Length)
        {
            return Status(0x6B00);
        }

        return new ResponseApdu(content.AsSpan(offset, Math.Min(c.Ne == 0 ? 256 : c.Ne, content.Length - offset)).ToArray(), 0x9000);
    }

    private ResponseApdu ReadBinaryOdd(CommandApdu c)
    {
        if (selected is null || sm is null || c.Data is null || !files.TryGetValue(selected.Value, out var content))
        {
            return Status(0x6982);
        }

        var offsetBytes = Tlv.Unwrap(c.Data, 0x54);
        var offset = 0;
        foreach (var b in offsetBytes)
        {
            offset = (offset << 8) | b;
        }

        if (offset >= content.Length)
        {
            return Status(0x6B00);
        }

        var room = Math.Max(1, (c.Ne == 0 ? 256 : c.Ne) - 4);
        return new ResponseApdu(Tlv.Wrap(0x53, content.AsSpan(offset, Math.Min(room, content.Length - offset))), 0x9000);
    }

    private ResponseApdu GetChallenge(CommandApdu c)
    {
        if (!access.Bac || c.Ne != 8)
        {
            return Status(0x6D00);
        }

        bacChallenge = RandomNumberGenerator.GetBytes(8);
        return new ResponseApdu(bacChallenge, 0x9000);
    }

    private ResponseApdu ExternalAuthenticate(CommandApdu c)
    {
        if (bacChallenge is null || c.Data is not { Length: 40 })
        {
            return Status(0x6985);
        }

        var seed = Primitives.Sha1(Mrz.Ascii(key.Information()))[..16];
        var kEnc = Primitives.DeriveKey(seed, Primitives.EncCounter, SmCipher.TripleDes);
        var kMac = Primitives.DeriveKey(seed, Primitives.MacCounter, SmCipher.TripleDes);
        var eIfd = c.Data[..32];
        if (!CryptographicOperations.FixedTimeEquals(Primitives.Mac(SmCipher.TripleDes, kMac, eIfd, padInput: true), c.Data.AsSpan(32)))
        {
            bacChallenge = null;
            return Status(0x6300);
        }

        var s = Primitives.DecryptCbc(SmCipher.TripleDes, kEnc, new byte[8], eIfd);
        if (!s.AsSpan(8, 8).SequenceEqual(bacChallenge))
        {
            bacChallenge = null;
            return Status(0x6300);
        }

        var rndIfd = s[..8];
        var kIcc = RandomNumberGenerator.GetBytes(16);
        var eIcc = Primitives.EncryptCbc(SmCipher.TripleDes, kEnc, new byte[8], [.. bacChallenge, .. rndIfd, .. kIcc]);
        var mIcc = Primitives.Mac(SmCipher.TripleDes, kMac, eIcc, padInput: true);
        var sessionSeed = new byte[16];
        for (var i = 0; i < 16; i++)
        {
            sessionSeed[i] = (byte)(s[16 + i] ^ kIcc[i]);
        }

        // The response goes out in the clear; secure messaging starts with the next command.
        var response = new ResponseApdu([.. eIcc, .. mIcc], 0x9000);
        sm = new SecureMessaging(
            SmCipher.TripleDes,
            Primitives.DeriveKey(sessionSeed, Primitives.EncCounter, SmCipher.TripleDes),
            Primitives.DeriveKey(sessionSeed, Primitives.MacCounter, SmCipher.TripleDes),
            [.. bacChallenge.AsSpan(4, 4), .. rndIfd.AsSpan(4, 4)]);
        bacChallenge = null;
        return response;
    }

    private ResponseApdu InternalAuthenticate(CommandApdu c)
    {
        if (sm is null || chipKeys is not { HasActiveAuthentication: true } || c.Data is not { Length: ChipAuthenticity.ChallengeLength })
        {
            return Status(sm is null ? (ushort)0x6982 : (ushort)0x6D00);
        }

        return new ResponseApdu(chipKeys.Sign(c.Data), 0x9000);
    }

    private ResponseApdu ChipAuthenticate(CommandApdu c)
    {
        chipAuthenticationPending = false;
        try
        {
            var point = chipKeys!.Curve.Decode(Tlv.Unwrap(Tlv.Unwrap(c.Data ?? [], 0x7C), 0x80));
            var secret = chipKeys.Curve.Fixed(chipKeys.Curve.Multiply(chipKeys.ChipAuthenticationPrivate, point).X);
            var cipher = ChipAuthenticity.CaCipherFor(chipKeys.ChipAuthenticationProtocol)!.Value;
            nextSm = ChipAuthenticity.Session(cipher, secret);
            return cipher == SmCipher.TripleDes ? Status(0x9000) : new ResponseApdu(Tlv.Wrap(0x7C, []), 0x9000);
        }
        catch (ChipException)
        {
            return Status(0x6A80);
        }
    }

    private ResponseApdu ManageSecurityEnvironment(CommandApdu c)
    {
        if (c.P1 == 0x41 && c.P2 == 0xA6 && sm is not null)
        {
            // MSE:Set KAT, Chip Authentication with 3DES session keys: the ephemeral key comes with the command.
            if (chipKeys is not { HasChipAuthentication: true } || ChipAuthenticity.CaCipherFor(chipKeys.ChipAuthenticationProtocol) != SmCipher.TripleDes
                || Tlv.Find(c.Data ?? [], 0x91) is not { } ephemeral)
            {
                return Status(0x6A80);
            }

            return ChipAuthenticate(new CommandApdu(0x00, 0x86, 0x00, 0x00, Tlv.Wrap(0x7C, Tlv.Wrap(0x80, ephemeral))));
        }

        if (c.P1 == 0x41 && c.P2 == 0xA4 && sm is not null)
        {
            var mechanism = Tlv.Find(c.Data ?? [], 0x80);
            chipAuthenticationPending = chipKeys is { HasChipAuthentication: true } && mechanism is not null
                && mechanism.AsSpan().SequenceEqual(PaceProtocols.OidContent(chipKeys.ChipAuthenticationProtocol));
            return Status(chipAuthenticationPending ? (ushort)0x9000 : (ushort)0x6A80);
        }

        if (access.PaceProtocol is null || c.P1 != 0xC1 || c.P2 != 0xA4 || c.Data is null)
        {
            return Status(0x6A80);
        }

        var oid = Tlv.Find(c.Data, 0x80);
        var reference = Tlv.Find(c.Data, 0x83);
        var parameter = Tlv.Find(c.Data, 0x84);
        if (oid is null || !oid.AsSpan().SequenceEqual(PaceProtocols.OidContent(access.PaceProtocol)) || reference is not [0x01]
            || (parameter is not null && (parameter.Length != 1 || parameter[0] != access.PaceParameterId)))
        {
            return Status(0x6A80);
        }

        sm = null;
        pace = new PaceState(PaceProtocols.CipherFor(access.PaceProtocol)!.Value, StandardizedCurves.For(access.PaceParameterId)!);
        return Status(0x9000);
    }

    private ResponseApdu GeneralAuthenticate(CommandApdu c)
    {
        if (pace is null || c.Data is null)
        {
            return Status(0x6985);
        }

        byte[] input;
        try
        {
            input = Tlv.Unwrap(c.Data, 0x7C);
        }
        catch (ChipException)
        {
            return Status(0x6A80);
        }

        var state = pace;
        var curve = state.Curve;
        try
        {
            switch (state.Step)
            {
                case 0:
                    state.Nonce = RandomNumberGenerator.GetBytes(Primitives.BlockSize(state.Cipher));
                    state.Step = 1;
                    var z = Primitives.EncryptCbc(state.Cipher, PaceProtocols.PasswordKey(key, state.Cipher), new byte[Primitives.BlockSize(state.Cipher)], state.Nonce);
                    return Dynamic(Tlv.Wrap(0x80, z));
                case 1:
                    var readerMap = curve.Decode(Tlv.Unwrap(input, 0x81));
                    var mapPrivate = curve.RandomScalar();
                    var h = curve.Multiply(mapPrivate, readerMap);
                    var s = new BigInteger(state.Nonce, isUnsigned: true, isBigEndian: true);
                    state.Mapped = curve.WithGenerator(curve.Add(curve.Multiply(s, curve.G), h));
                    state.Step = 2;
                    return Dynamic(Tlv.Wrap(0x82, curve.Encode(curve.Multiply(mapPrivate, curve.G))));
                case 2:
                    state.ReaderEphemeral = Tlv.Unwrap(input, 0x83);
                    var readerPoint = curve.Decode(state.ReaderEphemeral);
                    var ephemeralPrivate = state.Mapped!.RandomScalar();
                    state.ChipEphemeral = curve.Encode(state.Mapped.Multiply(ephemeralPrivate, state.Mapped.G));
                    var shared = state.Mapped.Multiply(ephemeralPrivate, readerPoint);
                    state.KEnc = Primitives.DeriveKey(curve.Fixed(shared.X), Primitives.EncCounter, state.Cipher);
                    state.KMac = Primitives.DeriveKey(curve.Fixed(shared.X), Primitives.MacCounter, state.Cipher);
                    state.Step = 3;
                    return Dynamic(Tlv.Wrap(0x84, state.ChipEphemeral));
                default:
                    var token = Tlv.Unwrap(input, 0x85);
                    var expected = PaceProtocols.AuthenticationToken(state.Cipher, state.KMac!, access.PaceProtocol!, state.ChipEphemeral!);
                    pace = null;
                    if (!CryptographicOperations.FixedTimeEquals(token, expected))
                    {
                        return Status(0x6300);
                    }

                    var answer = Dynamic(Tlv.Wrap(0x86, PaceProtocols.AuthenticationToken(state.Cipher, state.KMac!, access.PaceProtocol!, state.ReaderEphemeral!)));
                    sm = new SecureMessaging(state.Cipher, state.KEnc!, state.KMac!, []);
                    return answer;
            }
        }
        catch (ChipException)
        {
            pace = null;
            return Status(0x6A80);
        }

        static ResponseApdu Dynamic(byte[] content) => new(Tlv.Wrap(0x7C, content), 0x9000);
    }

    private static ResponseApdu Status(ushort sw) => new([], sw);

    private sealed class PaceState(SmCipher cipher, EcCurve curve)
    {
        public SmCipher Cipher { get; } = cipher;

        public EcCurve Curve { get; } = curve;

        public int Step { get; set; }

        public byte[] Nonce { get; set; } = [];

        public EcCurve? Mapped { get; set; }

        public byte[]? ReaderEphemeral { get; set; }

        public byte[]? ChipEphemeral { get; set; }

        public byte[]? KEnc { get; set; }

        public byte[]? KMac { get; set; }
    }
}
