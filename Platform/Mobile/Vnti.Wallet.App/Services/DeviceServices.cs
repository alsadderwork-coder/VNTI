using System.Security.Cryptography;
using Vnti.Mrtd;

namespace Vnti.Wallet.App.Services;

/// <summary>Reads the passport chip over NFC (Android IsoDep). Unavailable on phones without NFC and off Android.</summary>
public interface IPassportChipReader
{
    /// <summary>Null when the chip can be read; otherwise why not, for the traveller.</summary>
    string? Unavailable { get; }

    /// <summary>Waits for the passport to be held to the phone, then reads EF.COM, DG1, EF.SOD and DG2.</summary>
    Task<ChipReadResult> ReadAsync(MrzKey key, IProgress<ChipReadProgress> progress, CancellationToken ct);
}

/// <summary>Reads the machine readable zone from a photo of the passport data page.</summary>
public interface IMrzScanner
{
    bool IsAvailable { get; }

    /// <summary>Null when no MRZ with valid check digits was found.</summary>
    Task<MrzData?> ScanAsync(CancellationToken ct);
}

/// <summary>
/// Stand-in for a KYC provider's capture SDK (the pilot's KYC is the simulator): it takes a selfie with the
/// camera and derives the capture reference the simulator expects. The photo never leaves the phone. A real
/// provider SDK replaces this class; liveness and injection detection are the provider's duty (SRS v1.2).
/// </summary>
public static class SimulatedKycCapture
{
    /// <summary>Pilot scenarios understood by the KYC simulator (see its page), for testing failures.</summary>
    public static readonly string[] Scenarios = ["genuine", "spoof", "nomatch", "lowmatch", "lowquality", "inject"];

    public static async Task<string?> CaptureFaceAsync(string scenario)
    {
        if (!MediaPicker.Default.IsCaptureSupported)
        {
            // Emulators without a camera: a random reference, so each capture is a new face for deduplication.
            return Reference(RandomNumberGenerator.GetBytes(32), scenario);
        }

        var photo = await MediaPicker.Default.CapturePhotoAsync(new MediaPickerOptions { Title = "Selfie for identity verification" });
        if (photo is null)
        {
            return null;
        }

        await using var stream = await photo.OpenReadAsync();
        var hash = await SHA256.HashDataAsync(stream);
        File.Delete(photo.FullPath);
        return Reference(hash, scenario);
    }

    private static string Reference(byte[] seed, string scenario) =>
        $"face-{Convert.ToHexString(seed)[..24].ToLowerInvariant()}{(scenario == "genuine" ? string.Empty : "-" + scenario)}";
}

/// <summary>Off Android (the library build): no NFC and no OCR.</summary>
public sealed class UnsupportedChipReader : IPassportChipReader
{
    public string? Unavailable => "Reading the passport chip needs an Android phone with NFC.";

    public Task<ChipReadResult> ReadAsync(MrzKey key, IProgress<ChipReadProgress> progress, CancellationToken ct) =>
        throw new PlatformNotSupportedException(Unavailable);
}

public sealed class UnsupportedMrzScanner : IMrzScanner
{
    public bool IsAvailable => false;

    public Task<MrzData?> ScanAsync(CancellationToken ct) => Task.FromResult<MrzData?>(null);
}

/// <summary>Finds a TD3 MRZ in recognised text: two 44-character lines of MRZ characters with valid check digits.</summary>
public static class MrzText
{
    public static MrzData? Find(IEnumerable<string> lines, DateOnly today)
    {
        var candidates = lines
            .Select(l => new string(l.ToUpperInvariant().Where(c => !char.IsWhiteSpace(c)).Select(c => c == '«' ? '<' : c).ToArray()))
            .Where(l => l.Length is >= 40 and <= 46 && l.Count(c => c == '<') >= 2)
            .Select(l => l.Length >= 44 ? l[..44] : l.PadRight(44, '<'))
            .ToList();
        for (var i = 0; i + 1 < candidates.Count; i++)
        {
            foreach (var second in Variants(candidates[i + 1]))
            {
                if (Mrz.ParseTd3(candidates[i] + "\n" + second, today) is { CheckDigitsValid: true } data)
                {
                    return data;
                }
            }
        }

        return null;
    }

    // OCR confuses O and 0 most often; the numeric fields of line 2 never hold letters O.
    private static IEnumerable<string> Variants(string line)
    {
        yield return line;
        var chars = line.ToCharArray();
        foreach (var range in new[] { (13, 20), (21, 28), (43, 44) })
        {
            for (var k = range.Item1; k < range.Item2; k++)
            {
                chars[k] = chars[k] switch { 'O' => '0', 'I' => '1', 'B' => '8', 'S' => '5', _ => chars[k] };
            }
        }

        yield return new string(chars);
    }
}
