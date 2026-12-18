using Vnti.Core.Services.Messaging;

namespace Vnti.Core.Services.Catalogue;

/// <summary>Prices an application from the pinned fee schedule (FR-PAY dynamic fee lines, paid expedite).</summary>
public static class FeeCalculator
{
    /// <summary>Prices a product. A line whose exempt nationalities include the applicant's is quoted at zero and marked exempted.</summary>
    public static FeeQuote Quote(ProductDefinition definition, bool expedited, string? nationality = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.TakesPayment ? Quote(definition.Fees, definition.Currency, definition.ExpediteAvailable, expedited, nationality) : Free(definition.Currency, definition.ExpediteAvailable, expedited);
    }

    /// <summary>
    /// ADR-049 decision 4: what a destination will charge, from its published product as the home catalogue mirrors it,
    /// with the operator's platform line of the publication's snapshot. The destination's own quote stays the authority.
    /// </summary>
    public static FeeQuote Quote(ProductPublication publication, bool expedited, string? nationality = null)
    {
        ArgumentNullException.ThrowIfNull(publication);
        var quote = publication.TakesPayment ? Quote(publication.Fees, publication.Currency, publication.ExpediteAvailable, expedited, nationality) : Free(publication.Currency, publication.ExpediteAvailable, expedited);
        var platform = publication.PlatformFee;
        var amount = platform is null ? 0 : decimal.Round(expedited && platform.ExpeditedAmount is { } e ? e : platform.Amount, 2, MidpointRounding.ToEven);
        if (quote.Total <= 0 || amount <= 0)
        {
            return quote;
        }

        return new FeeQuote(quote.Currency, [.. quote.Lines, new FeeLineQuote(Payments.PlatformFee.LineCode, platform!.Label, amount, FeeRecipients.Platform)], quote.Total + amount);
    }

    /// <summary>
    /// ADR-049 decision 4: a destination's quote in the collecting country's currency, at the rate that country set
    /// (units of its currency for one unit of the other). Null when it needs a rate the collector has not set.
    /// </summary>
    public static FeeQuote? Convert(FeeQuote quote, string toCurrency, IReadOnlyDictionary<string, decimal>? rates)
    {
        ArgumentNullException.ThrowIfNull(quote);
        if (string.Equals(quote.Currency, toCurrency, StringComparison.OrdinalIgnoreCase))
        {
            return quote;
        }

        if (rates is null || !rates.TryGetValue(quote.Currency.ToUpperInvariant(), out var rate) || rate <= 0)
        {
            return null;
        }

        var lines = quote.Lines.Select(l => l with { Amount = decimal.Round(l.Amount * rate, 2, MidpointRounding.ToEven) }).ToList();
        return new FeeQuote(toCurrency, lines, lines.Sum(l => l.Amount));
    }

    /// <summary>ADR-059: a service that takes no payment is quoted at zero with no lines, so no checkout opens and no platform fee is added.</summary>
    private static FeeQuote Free(string currency, bool expediteAvailable, bool expedited) =>
        expedited && !expediteAvailable ? throw new InvalidOperationException("This product does not offer expedited processing.") : new FeeQuote(currency, [], 0);

    private static FeeQuote Quote(IReadOnlyList<FeeLineDefinition> fees, string currency, bool expediteAvailable, bool expedited, string? nationality)
    {
        if (expedited && !expediteAvailable)
        {
            throw new InvalidOperationException("This product does not offer expedited processing.");
        }

        var lines = fees
            .Where(f => f.AppliesWhen == FeeConditions.Always || (expedited && f.AppliesWhen == FeeConditions.Expedited))
            .Select(f => f.ExemptNationalities?.Contains(nationality ?? string.Empty, StringComparer.Ordinal) == true
                ? new FeeLineQuote(f.Code, f.Label, 0, FeeRecipients.Of(f.Recipient), Exempted: true)
                : new FeeLineQuote(f.Code, f.Label, decimal.Round(f.Amount, 2, MidpointRounding.ToEven), FeeRecipients.Of(f.Recipient)))
            .ToList();
        return new FeeQuote(currency, lines, lines.Sum(l => l.Amount));
    }
}
