using System.Text;

namespace Vnti.Mrtd;

/// <summary>Elementary files of the eMRTD application read by the app (Doc 9303 Part 10).</summary>
public static class LdsFiles
{
    public const ushort Com = 0x011E;
    public const ushort Sod = 0x011D;
    public const ushort CardAccess = 0x011C;
    public const ushort Dg1 = 0x0101;
    public const ushort Dg2 = 0x0102;

    /// <summary>The eMRTD application identifier A0 00 00 02 47 10 01.</summary>
    public static readonly byte[] ApplicationId = [0xA0, 0x00, 0x00, 0x02, 0x47, 0x10, 0x01];

    public static ushort ForDataGroup(int number) => number is >= 1 and <= 16 ? (ushort)(0x0100 + number) : throw new ArgumentOutOfRangeException(nameof(number));
}

/// <summary>Parsing of the data groups the app shows the traveller.</summary>
public static class Lds
{
    /// <summary>DG1: 61 { 5F1F MRZ }.</summary>
    /// <summary>The data group tags EF.COM lists (DO'5C): 61 DG1, 75 DG2, 6E DG14, 6F DG15, ...</summary>
    public static IReadOnlySet<byte> ComTags(ReadOnlySpan<byte> com)
    {
        try
        {
            return (Tlv.Find(Tlv.Unwrap(com, 0x60), 0x5C) ?? []).ToHashSet();
        }
        catch (ChipException)
        {
            return new HashSet<byte>();
        }
    }

    /// <summary>EF.COM for LDS 1.7 listing the given data group tags (simulated chips and tests).</summary>
    public static byte[] EncodeCom(params byte[] tags) => Tlv.Wrap(0x60, [.. Tlv.Wrap(0x5F01, "0107"u8), .. Tlv.Wrap(0x5C, tags)]);

    public static string Dg1Mrz(ReadOnlySpan<byte> dg1)
    {
        var inner = Tlv.Unwrap(dg1, 0x61);
        var mrz = Tlv.Find(inner, 0x5F1F) ?? throw new ChipException("DG1 has no MRZ data object");
        return Encoding.ASCII.GetString(mrz);
    }

    public static byte[] EncodeDg1(string mrz) => Tlv.Wrap(0x61, Tlv.Wrap(0x5F1F, Encoding.ASCII.GetBytes(mrz)));

    /// <summary>
    /// The first facial image in DG2 (ISO/IEC 19794-5 inside the biometric data block 5F2E or 7F2E), found
    /// by its JPEG or JPEG 2000 signature. Shown to the traveller only; it is not sent to the platform.
    /// </summary>
    public static (byte[] Image, string MediaType)? Dg2Face(ReadOnlySpan<byte> dg2)
    {
        ReadOnlySpan<byte> jpeg = [0xFF, 0xD8, 0xFF];
        ReadOnlySpan<byte> jp2 = [0x00, 0x00, 0x00, 0x0C, 0x6A, 0x50, 0x20, 0x20];
        ReadOnlySpan<byte> j2k = [0xFF, 0x4F, 0xFF, 0x51];
        foreach (var (signature, mediaType) in new[] { (jpeg.ToArray(), "image/jpeg"), (jp2.ToArray(), "image/jp2"), (j2k.ToArray(), "image/j2k") })
        {
            var at = dg2.IndexOf(signature);
            if (at >= 0)
            {
                return (dg2[at..].ToArray(), mediaType);
            }
        }

        return null;
    }
}
