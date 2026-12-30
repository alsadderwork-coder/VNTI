using System.Globalization;
using Vnti.Core.Services.Catalogue;

namespace Vnti.Core.Services.Applications;

/// <summary>
/// ADR-093: the question about unpaid fines to a country's own national system, and its answer. The national system owns the
/// fines and takes their payment; VNTI keeps this answer with the trip and nothing else.
/// </summary>
public static class Fines
{
    public const string None = "none";
    public const string Unpaid = "unpaid";
    public const string NotChecked = "not-checked";

    public sealed record Answer(string Result, decimal? Amount = null, string? Currency = null, string? Reference = null);

    /// <summary>POST fines/unpaid with the passport and date of birth; answers { unpaid, amount, currency, reference }.</summary>
    public static HttpStepConfig Question(string connection) => new(connection, "POST", "fines/unpaid",
        [new HttpField("documentNumber", HttpFacts.DocumentNumber), new HttpField("issuingCountry", HttpFacts.DocumentIssuingCountry), new HttpField("dateOfBirth", HttpFacts.DateOfBirth)],
        [new HttpOutput("unpaid", "/unpaid"), new HttpOutput("amount", "/amount"), new HttpOutput("currency", "/currency"), new HttpOutput("reference", "/reference")]);

    /// <summary>Anything but a clear yes or no is "not checked", never "none".</summary>
    public static Answer Read(IReadOnlyDictionary<string, string> outputs)
    {
        ArgumentNullException.ThrowIfNull(outputs);
        return outputs.GetValueOrDefault("unpaid") switch
        {
            "false" => new Answer(None),
            "true" => new Answer(Unpaid,
                decimal.TryParse(outputs.GetValueOrDefault("amount"), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) && amount >= 0 ? amount : null,
                outputs.GetValueOrDefault("currency") is { Length: 3 } currency && currency.All(char.IsAsciiLetterUpper) ? currency : null,
                outputs.GetValueOrDefault("reference") is { Length: > 0 } reference ? reference[..Math.Min(reference.Length, 60)] : null),
            _ => new Answer(NotChecked),
        };
    }
}
