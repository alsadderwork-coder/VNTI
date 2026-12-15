using Vnti.Core.Services.Messaging;

namespace Vnti.Core.Services.Catalogue;

/// <summary>Prices an application from the pinned fee schedule (FR-PAY dynamic fee lines, paid expedite).</summary>
public static class FeeCalculator
{
    /// <summary>Prices a product. A line whose exempt nationalities include the applicant's is quoted at zero and marked exempted.</summary>
    public static FeeQuote Quote(ProductDefinition definition, bool expedited, string? nationality = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (expedited && !definition.ExpediteAvailable)
        {
            throw new InvalidOperationException("This product does not offer expedited processing.");
        }

        var lines = definition.Fees
            .Where(f => f.AppliesWhen == FeeConditions.Always || (expedited && f.AppliesWhen == FeeConditions.Expedited))
            .Select(f => f.ExemptNationalities?.Contains(nationality ?? string.Empty, StringComparer.Ordinal) == true
                ? new FeeLineQuote(f.Code, f.Label, 0, FeeRecipients.Of(f.Recipient), Exempted: true)
                : new FeeLineQuote(f.Code, f.Label, decimal.Round(f.Amount, 2, MidpointRounding.ToEven), FeeRecipients.Of(f.Recipient)))
            .ToList();
        return new FeeQuote(definition.Currency, lines, lines.Sum(l => l.Amount));
    }
}
