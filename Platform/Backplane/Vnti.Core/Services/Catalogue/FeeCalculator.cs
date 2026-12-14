using Vnti.Core.Services.Messaging;

namespace Vnti.Core.Services.Catalogue;

/// <summary>Prices an application from the pinned fee schedule (FR-PAY dynamic fee lines, paid expedite).</summary>
public static class FeeCalculator
{
    public static FeeQuote Quote(ProductDefinition definition, bool expedited)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (expedited && !definition.ExpediteAvailable)
        {
            throw new InvalidOperationException("This product does not offer expedited processing.");
        }

        var lines = definition.Fees
            .Where(f => f.AppliesWhen == FeeConditions.Always || (expedited && f.AppliesWhen == FeeConditions.Expedited))
            .Select(f => new FeeLineQuote(f.Code, f.Label, decimal.Round(f.Amount, 2, MidpointRounding.ToEven)))
            .ToList();
        return new FeeQuote(definition.Currency, lines, lines.Sum(l => l.Amount));
    }
}
