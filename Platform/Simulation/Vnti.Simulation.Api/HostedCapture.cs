using System.Security.Cryptography;

namespace Vnti.Simulation.Api;

/// <summary>
/// The home identity check as a provider-hosted capture (Ahmad 22 December 2026): the traveller portal sends the traveller
/// to this page, the traveller "reads the chip" and "takes a selfie", and the page sends them back to the portal with a
/// capture reference. The portal hands that reference to its home service, which asks <c>/kyc/v1/verifications</c> for
/// the outcome, as before. The reference carries the outcome chosen here in the words that endpoint reads (for example
/// <c>spoof</c>), so the KYC contract is unchanged. Synthetic only; no camera is used: the
/// pictures of the check are drawn (<see cref="SyntheticPortrait"/>).
/// </summary>
public static class HostedCapture
{
    private static readonly Dictionary<string, string> Outcomes = new(StringComparer.Ordinal)
    {
        ["passed"] = string.Empty,
        ["lowmatch"] = "lowmatch",
        ["nomatch"] = "nomatch",
        ["spoof"] = "spoof",
        ["inject"] = "inject",
        ["lowquality"] = "lowquality",
        ["otherperson"] = "otherperson",
    };

    public static string Page(string? country, string? returnTo, CivilRegisterOptions register)
    {
        if (returnTo is null)
        {
            return SimUi.Page("Identity verification", IdentitySessions.Brand, "#0f766e", """
                <div class="card" style="max-width:560px;margin:0 auto"><h1>Nothing to verify</h1>
                <p class="lead">Open this page from your traveller portal's identity step; it brings you here and takes you back.</p></div>
                """);
        }

        var home = string.IsNullOrWhiteSpace(country) ? "your home country" : SimUi.E(SimUi.CountryName(country));
        // Choosing "All checks pass" does not put a passport on the register, so the page says what else decides.
        var registerNote = register is { Enabled: true, Enforce: true } && string.Equals(country, CivilRegisterEndpoints.Alpha2(register.Country), StringComparison.OrdinalIgnoreCase)
            ? $"<p class=\"muted\">These choices decide the chip and selfie only. Document authenticity of a {SimUi.E(register.Country)} passport is decided by the <a href=\"/registry/{register.Country.ToLowerInvariant()}\" target=\"_blank\" rel=\"noopener\">civil register</a>: the person must be on it with the same passport number, names and date of birth.</p>"
            : string.Empty;
        const string outcomes = """
            <label class="opt"><input type="radio" name="outcome" value="passed" checked> All checks pass</label>
            <label class="opt"><input type="radio" name="outcome" value="lowmatch"> Low face match (officer review)</label>
            <label class="opt"><input type="radio" name="outcome" value="nomatch"> Face does not match the chip photo</label>
            <label class="opt"><input type="radio" name="outcome" value="spoof"> Liveness fails (spoof)</label>
            <label class="opt"><input type="radio" name="outcome" value="inject"> Injected or virtual camera</label>
            <label class="opt"><input type="radio" name="outcome" value="lowquality"> Poor quality capture</label>
            <label class="opt"><input type="radio" name="outcome" value="otherperson"> Different person from the previous passport</label>
            """;
        var hidden = $"<input type=\"hidden\" name=\"return\" value=\"{SimUi.E(returnTo)}\">";
        var lead = $"{home} asks {IdentitySessions.Brand} to confirm that you are the holder of the passport in your profile. It takes about a minute.";
        return IdentitySessions.Wizard("/capture", lead, home, "<dt>Chip</dt><dd>Read (simulated)</dd>", registerNote + outcomes, hidden, sendsPhotos: true);
    }

    /// <summary>Sends the traveller back with <c>capture=&lt;reference&gt;</c> added to the return address.</summary>
    public static IResult Complete(string outcome, string? returnTo)
    {
        if (returnTo is null)
        {
            return Results.BadRequest("A return address is required.");
        }

        var words = Outcomes.TryGetValue(outcome, out var w) ? w : string.Empty;
        var reference = "simid-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)) + (words.Length == 0 ? string.Empty : "-" + words);
        var separator = returnTo.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return Results.Redirect($"{returnTo}{separator}capture={Uri.EscapeDataString(reference)}");
    }
}
