using Vnti.Core.Services.Messaging;

namespace Vnti.Core.Services.Payments;

/// <summary>
/// The operator's platform fee for one destination country (ADR-032 A4), from a schedule the operator signed.
/// Amounts include tax at <see cref="TaxRatePercent"/>. The expedited amount, when set, replaces the amount for
/// expedited applications.
/// </summary>
public sealed record PlatformFee(
    string Country,
    string Currency,
    decimal Amount,
    decimal? ExpeditedAmount,
    string Label,
    string? AccountCode,
    decimal? TaxRatePercent,
    string Version)
{
    /// <summary>The quote line code of the platform fee; products may not use it.</summary>
    public const string LineCode = "vnti-service-fee";

    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (Country.Length != 2)
        {
            problems.Add("country must be an alpha-2 code");
        }

        if (Currency.Length != 3)
        {
            problems.Add("currency must be an ISO 4217 code");
        }

        if (Amount < 0 || ExpeditedAmount < 0)
        {
            problems.Add("amounts must not be negative");
        }

        if (TaxRatePercent is < 0 or > 100)
        {
            problems.Add("tax rate must be between 0 and 100");
        }

        if (string.IsNullOrWhiteSpace(Label) || string.IsNullOrWhiteSpace(Version))
        {
            problems.Add("label and version are required");
        }

        return problems;
    }

    /// <summary>
    /// Adds the platform line to a quote. Nothing is added when no government line is charged (everything waived) or
    /// the amount is zero; a schedule in another currency than the product is not applied and the reason is returned.
    /// </summary>
    public (FeeQuote Quote, string? NotApplied) AddTo(FeeQuote quote, bool expedited)
    {
        ArgumentNullException.ThrowIfNull(quote);
        var amount = decimal.Round(expedited && ExpeditedAmount is { } e ? e : Amount, 2, MidpointRounding.ToEven);
        if (quote.Total <= 0 || amount <= 0)
        {
            return (quote, null);
        }

        if (!string.Equals(quote.Currency, Currency, StringComparison.OrdinalIgnoreCase))
        {
            return (quote, $"platform fee schedule {Version} is in {Currency}, the product in {quote.Currency}");
        }

        var lines = quote.Lines.Append(new FeeLineQuote(LineCode, Label, amount, FeeRecipients.Platform, false, AccountCode, TaxRatePercent)).ToList();
        return (new FeeQuote(quote.Currency, lines, quote.Total + amount), null);
    }
}

/// <summary>Where a node gets the operator's current platform fee (ADR-032 A4). Null when it has none.</summary>
public interface IPlatformFeeSource
{
    Task<PlatformFee?> CurrentAsync(CancellationToken cancellationToken);
}
