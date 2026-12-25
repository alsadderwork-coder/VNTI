using System.Text.Json;

namespace Vnti.Wallet.App.Services;

/// <summary>
/// What the operator published for the first screen (ADR-073, ADR-081): the title, the text, notices, steps and questions.
/// The last answer is kept on the phone, so the next start shows it at once and it is there without a connection.
/// </summary>
internal static class LandingContent
{
    private const string Key = "landing";

    public static SharedContent? Current
    {
        get
        {
            try
            {
                return Preferences.Default.Get(Key, string.Empty) is { Length: > 0 } saved ? JsonSerializer.Deserialize<SharedContent>(saved) : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    /// <summary>Asks for it again; false when nothing changed or there was no answer.</summary>
    public static async Task<bool> RefreshAsync(HomeApi api)
    {
        try
        {
            // The potential countries have their own page, which asks for them itself.
            var content = (await api.SharedContentAsync(CancellationToken.None, quiet: true))?.Content;
            var now = content is null ? string.Empty : JsonSerializer.Serialize(content with { PotentialCountries = null });
            if (now == Preferences.Default.Get(Key, string.Empty))
            {
                return false;
            }

            Preferences.Default.Set(Key, now);
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or HomeException or TaskCanceledException or JsonException)
        {
            return false;
        }
    }
}
