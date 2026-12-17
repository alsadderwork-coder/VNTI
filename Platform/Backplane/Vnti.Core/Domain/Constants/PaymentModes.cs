namespace Vnti.Core.Domain.Constants;

/// <summary>ADR-049 decision 4: how the first approving country takes payment for a submission.</summary>
public static class PaymentModes
{
    /// <summary>Each country charges its own fee when its application starts (ADR-032).</summary>
    public const string PerCountry = "perCountry";

    /// <summary>The first approver collects every fee in one checkout and owes each destination its share.</summary>
    public const string OnePayment = "single";

    public static bool IsKnown(string? value) => value is PerCountry or OnePayment;
}

/// <summary>ADR-049 decision 8: when the home service issues the card after every country decided.</summary>
public static class CardIssueModes
{
    public const string Automatic = "automatic";
    public const string OnRequest = "onRequest";

    public static bool IsKnown(string? value) => value is Automatic or OnRequest;
}
