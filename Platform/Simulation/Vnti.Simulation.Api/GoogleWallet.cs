using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Vnti.Simulation.Api;

/// <summary>
/// Stands in for Google's "save to wallet" page (ADR-082) while there is no issuer account: reads the pass in the link and
/// shows what Google Wallet would receive. It keeps nothing and does not check the signature.
/// </summary>
public static class GoogleWallet
{
    public static IResult Save(string token)
    {
        JsonElement pass;
        try
        {
            var body = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
            using var claims = JsonDocument.Parse(Convert.FromBase64String(body.PadRight((body.Length + 3) / 4 * 4, '=')));
            pass = claims.RootElement.GetProperty("payload").GetProperty("genericObjects")[0].Clone();
        }
        catch (Exception e) when (e is FormatException or JsonException or IndexOutOfRangeException or KeyNotFoundException or InvalidOperationException)
        {
            return Results.BadRequest(new { error = "not a pass" });
        }

        var rows = new StringBuilder();
        foreach (var module in pass.GetProperty("textModulesData").EnumerateArray())
        {
            rows.Append(CultureInfo.InvariantCulture, $"<tr><th>{E(module.GetProperty("header"))}</th><td>{E(module.GetProperty("body"))}</td></tr>");
        }

        return Results.Content(Html.Page("Simulated Google Wallet", $"""
            <p>This page stands in for Google Wallet. With an issuer account, the phone now offers this card in Google Wallet itself.</p>
            <h2>{E(Value(pass, "cardTitle"))}</h2>
            <p><strong>{E(Value(pass, "header"))}</strong></p>
            <table>{rows}</table>
            """), "text/html");
    }

    private static JsonElement Value(JsonElement pass, string name) => pass.GetProperty(name).GetProperty("defaultValue").GetProperty("value");

    private static string E(JsonElement value) => WebUtility.HtmlEncode(value.GetString() ?? string.Empty);
}
