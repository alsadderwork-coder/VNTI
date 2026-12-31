namespace Vnti.Mrtd;

public enum ChipAccessProtocol
{
    Pace,
    Bac,
}

public sealed record ChipReadOptions(bool ReadFace = true, bool AllowBacFallback = true);

/// <summary>Where a read is, for the holder: open the chip, read its files, check that it is no copy.</summary>
public enum ChipReadPhase
{
    Open,
    Read,
    Check,
}

public sealed record ChipReadProgress(string Step, int BytesRead, int BytesTotal)
{
    public const string Access = "access";
    public const string Authenticity = "authenticity";

    public ChipReadPhase Phase => Step switch { Access => ChipReadPhase.Open, Authenticity => ChipReadPhase.Check, _ => ChipReadPhase.Read };

    /// <summary>The share of the whole read that is done, 0 to 1. The photo (DG2) takes most of the time.</summary>
    public double Share
    {
        get
        {
            var (from, to) = Step switch
            {
                Access => (0.05, 0.05),
                "EF.COM" => (0.15, 0.16),
                "DG1" => (0.16, 0.18),
                "EF.SOD" => (0.18, 0.3),
                "DG2" => (0.3, 0.9),
                "DG14" => (0.9, 0.93),
                "DG15" => (0.93, 0.95),
                _ => (0.95, 0.95),
            };
            return BytesTotal > 0 ? from + ((to - from) * Math.Clamp((double)BytesRead / BytesTotal, 0, 1)) : from;
        }
    }
}

/// <summary>
/// What was read from the chip. <see cref="Sod"/> and <see cref="Dg1"/> go to the home service for Passive
/// Authentication, with <see cref="Dg14"/> and <see cref="Dg15"/> (public keys) when the chip has them;
/// <see cref="Dg2"/> (the portrait) goes to the traveller's own home service only with a real identity check, to be
/// compared with the live face, and is not stored there (ADR-075).
/// </summary>
public sealed record ChipReadResult(ChipAccessProtocol Protocol, SmCipher Cipher, byte[] Com, byte[] Sod, byte[] Dg1, byte[]? Dg2, MrzData? Mrz, byte[]? Dg14 = null, byte[]? Dg15 = null);

/// <summary>The chip's answers to the home service's authenticity challenges, relayed as they are.</summary>
public sealed record ChipAuthenticityAnswer(byte[]? ActiveAuthenticationSignature, byte[]? ChipAuthenticationResponse);

/// <summary>
/// Reads an ePassport chip (Doc 9303 Parts 10 and 11): PACE when EF.CardAccess offers a supported variant,
/// BAC otherwise (or when PACE fails and the fallback is allowed), then EF.COM, DG1, EF.SOD and optionally
/// DG2 under secure messaging, and DG14 and DG15 when EF.COM lists them. In the same session
/// <see cref="AuthenticateAsync"/> relays the home service's Active and Chip Authentication challenges (ADR-063), so the
/// server, not the phone, decides whether the chip is a copy.
/// </summary>
public sealed class PassportReader(IChipTransport transport, TimeProvider? timeProvider = null)
{
    // Under secure messaging a short response carries at most 223 plain bytes (Doc 9303 Part 11, 9.8.5 note).
    private const int Chunk = 0xDF;
    private const int OddChunk = 0xC0;

    private SecureMessaging? sm;

    public async Task<ChipReadResult> ReadAsync(MrzKey key, ChipReadOptions? options = null, IProgress<ChipReadProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        options ??= new ChipReadOptions();
        sm = null;
        var protocol = ChipAccessProtocol.Bac;

        progress?.Report(new(ChipReadProgress.Access, 0, 0));
        var paceInfo = await SupportedPaceAsync(cancellationToken);
        var refusal = ChipRefusal.None;
        if (paceInfo is not null)
        {
            try
            {
                sm = await Pace.RunAsync(transport, key, paceInfo, cancellationToken);
                protocol = ChipAccessProtocol.Pace;
            }
            catch (ChipException e) when (options.AllowBacFallback)
            {
                sm = null;
                refusal = e.Refusal;
            }
        }

        if (sm is null)
        {
            var select = await SendAsync(new CommandApdu(0x00, 0xA4, 0x04, 0x0C, LdsFiles.ApplicationId), cancellationToken);
            if (!select.IsSuccess)
            {
                // A chip with PACE only ends here after wrong details.
                throw new ChipException("this chip has no ePassport application", select.Sw) { Refusal = paceInfo is null ? ChipRefusal.NotPassport : refusal };
            }

            try
            {
                sm = await Bac.RunAsync(transport, key, cancellationToken);
            }
            catch (ChipException e) when (refusal is ChipRefusal.Details && e.Refusal is ChipRefusal.None)
            {
                throw new ChipException(e.Message, e) { Refusal = refusal };
            }
        }
        else
        {
            var select = await SendAsync(new CommandApdu(0x00, 0xA4, 0x04, 0x0C, LdsFiles.ApplicationId), cancellationToken);
            if (!select.IsSuccess)
            {
                throw new ChipException("selecting the ePassport application failed", select.Sw);
            }
        }

        var com = await ReadFileAsync(LdsFiles.Com, "EF.COM", progress, cancellationToken);
        var dg1 = await ReadFileAsync(LdsFiles.Dg1, "DG1", progress, cancellationToken);
        var sod = await ReadFileAsync(LdsFiles.Sod, "EF.SOD", progress, cancellationToken);
        var dg2 = options.ReadFace ? await ReadFileAsync(LdsFiles.Dg2, "DG2", progress, cancellationToken) : null;
        var listed = Lds.ComTags(com);
        var dg14 = listed.Contains(0x6E) ? await ReadFileAsync(LdsFiles.ForDataGroup(14), "DG14", progress, cancellationToken) : null;
        var dg15 = listed.Contains(0x6F) ? await ReadFileAsync(LdsFiles.ForDataGroup(15), "DG15", progress, cancellationToken) : null;
        var today = DateOnly.FromDateTime((timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime);
        return new ChipReadResult(protocol, sm.Cipher, com, sod, dg1, dg2, Mrz.Parse(Lds.Dg1Mrz(dg1), today), dg14, dg15);
    }

    /// <summary>
    /// After <see cref="ReadAsync"/>, in the same session: Active Authentication with the server's challenge, then Chip
    /// Authentication with the server's ephemeral key and the server's protected command. The chip then speaks under
    /// keys only the server holds, so this reader cannot send anything more.
    /// </summary>
    public async Task<ChipAuthenticityAnswer> AuthenticateAsync(byte[]? activeAuthenticationChallenge, ChipAuthenticationChallenge? chipAuthentication, CancellationToken cancellationToken = default)
    {
        if (sm is null)
        {
            throw new ChipException("read the chip first");
        }

        byte[]? signature = null;
        if (activeAuthenticationChallenge is { Length: ChipAuthenticity.ChallengeLength })
        {
            var answer = await SendAsync(ChipAuthenticity.ActiveAuthenticationCommand(activeAuthenticationChallenge), cancellationToken);
            signature = answer.IsSuccess ? answer.Data : null;
        }

        byte[]? response = null;
        if (chipAuthentication is not null)
        {
            foreach (var command in ChipAuthenticity.ReaderCommands(chipAuthentication))
            {
                var answer = await SendAsync(command, cancellationToken);
                if (!answer.IsSuccess)
                {
                    throw new ChipException("the chip refused Chip Authentication", answer.Sw);
                }
            }

            sm = null;
            response = await transport.TransceiveAsync(chipAuthentication.ProtectedCommand, cancellationToken);
        }

        return new ChipAuthenticityAnswer(signature, response);
    }

    private async Task<PaceInfo?> SupportedPaceAsync(CancellationToken cancellationToken)
    {
        // EF.CardAccess sits in the master file; READ BINARY by short file identifier 1C, no secure messaging.
        var response = await SendAsync(new CommandApdu(0x00, 0xB0, 0x9C, 0x00, null, 256), cancellationToken);
        if (!response.IsSuccess || response.Data.Length == 0)
        {
            return null;
        }

        try
        {
            var data = response.Data;
            var total = Tlv.EncodedLength(data);
            while (data.Length < total)
            {
                var more = await SendAsync(new CommandApdu(0x00, 0xB0, (byte)(data.Length >> 8), (byte)data.Length, null, Math.Min(Chunk, total - data.Length)), cancellationToken);
                if (!more.IsSuccess || more.Data.Length == 0)
                {
                    return null;
                }

                data = [.. data, .. more.Data];
            }

            return PaceProtocols.ParseCardAccess(data)
                .Where(p => PaceProtocols.CipherFor(p.Protocol) is not null && p.ParameterId is { } id && StandardizedCurves.For(id) is not null)
                .OrderByDescending(p => PaceProtocols.CipherFor(p.Protocol))
                .FirstOrDefault();
        }
        catch (Exception e) when (e is ChipException or System.Formats.Asn1.AsnContentException)
        {
            return null;
        }
    }

    private async Task<byte[]> ReadFileAsync(ushort fileId, string name, IProgress<ChipReadProgress>? progress, CancellationToken cancellationToken)
    {
        var select = await SendAsync(new CommandApdu(0x00, 0xA4, 0x02, 0x0C, [(byte)(fileId >> 8), (byte)fileId]), cancellationToken);
        if (!select.IsSuccess)
        {
            throw new ChipException($"{name} is not on this chip", select.Sw);
        }

        var head = await ReadAsync(0, 8, cancellationToken);
        var total = Tlv.EncodedLength(head);
        var buffer = new byte[total];
        head.AsSpan(0, Math.Min(head.Length, total)).CopyTo(buffer);
        var offset = Math.Min(head.Length, total);
        while (offset < total)
        {
            progress?.Report(new(name, offset, total));
            var part = await ReadAsync(offset, Math.Min(offset > 0x7FFF ? OddChunk : Chunk, total - offset), cancellationToken);
            if (part.Length == 0)
            {
                throw new ChipException($"{name} ended early");
            }

            part.AsSpan(0, Math.Min(part.Length, total - offset)).CopyTo(buffer.AsSpan(offset));
            offset += part.Length;
        }

        progress?.Report(new(name, total, total));
        return buffer;
    }

    private async Task<byte[]> ReadAsync(int offset, int length, CancellationToken cancellationToken)
    {
        if (offset <= 0x7FFF)
        {
            var response = await SendAsync(new CommandApdu(0x00, 0xB0, (byte)(offset >> 8), (byte)offset, null, length), cancellationToken);
            return response.IsSuccess || response.Sw == 0x6282 ? response.Data : throw new ChipException("READ BINARY failed", response.Sw);
        }

        // Offsets beyond 32767 need READ BINARY with the odd instruction: offset in DO'54, data in DO'53.
        var odd = await SendAsync(new CommandApdu(0x00, 0xB1, 0x00, 0x00, Tlv.Wrap(0x54, offset > 0xFFFF ? [(byte)(offset >> 16), (byte)(offset >> 8), (byte)offset] : [(byte)(offset >> 8), (byte)offset]), length + 4), cancellationToken);
        return odd.IsSuccess || odd.Sw == 0x6282 ? Tlv.Find(odd.Data, 0x53) ?? [] : throw new ChipException("READ BINARY (odd) failed", odd.Sw);
    }

    private async Task<ResponseApdu> SendAsync(CommandApdu command, CancellationToken cancellationToken)
    {
        if (sm is null)
        {
            return await SendAsync(transport, command, cancellationToken);
        }

        var raw = ResponseApdu.Parse(await transport.TransceiveAsync(sm.WrapCommand(command).Encode(), cancellationToken));
        if (raw.Data.Length == 0)
        {
            // A plain error status (6987/6988) means the chip dropped secure messaging.
            throw new ChipException("the chip ended secure messaging", raw.Sw);
        }

        return sm.UnwrapResponse(raw);
    }

    internal static async Task<ResponseApdu> SendAsync(IChipTransport transport, CommandApdu command, CancellationToken cancellationToken) =>
        ResponseApdu.Parse(await transport.TransceiveAsync(command.Encode(), cancellationToken));
}
