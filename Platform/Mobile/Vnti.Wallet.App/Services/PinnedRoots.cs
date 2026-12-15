using System.Text.Json.Nodes;
using Vnti.Wallet.Core;

namespace Vnti.Wallet.App.Services;

/// <summary>
/// The country roots this build carries (O13): Resources/Raw/pinned-roots.json, or the file named by the build property
/// VntiPinnedRoots (DevSetup writes Platform/Cloud/secrets/app-pinned-roots.json for the local stack). A release build
/// with no roots refuses to seal answers rather than trust a key only the home service vouches for.
/// </summary>
public static class PinnedRoots
{
    private static PinnedCountryRoots? _roots;

    public static async Task<PinnedCountryRoots> LoadAsync()
    {
        if (_roots is not null)
        {
            return _roots;
        }

        try
        {
            await using var stream = await FileSystem.Current.OpenAppPackageFileAsync("pinned-roots.json");
            using var reader = new StreamReader(stream);
            _roots = PinnedCountryRoots.Parse(await reader.ReadToEndAsync());
        }
        catch (FileNotFoundException)
        {
            _roots = PinnedCountryRoots.Empty;
        }

        return _roots;
    }

    /// <summary>The destination's answer key, accepted only from its root-signed entry.</summary>
    public static async Task<JsonObject> VerifyAsync(AnswerKeyView key)
    {
        var roots = await LoadAsync();
#if DEBUG
        // A debug build without the local stack's roots keeps working against it; the check runs once roots are built in.
        if (!roots.Any)
        {
            return key.Jwk;
        }
#endif
        return await roots.VerifyAnswerKeyAsync(key.Country, key.Jwk, key.SignedEntry, DateTimeOffset.UtcNow);
    }
}
