using Vnti.Wallet.App.Pages;

namespace Vnti.Wallet.App.Services;

/// <summary>
/// Paying as on the portal (ADR-074, ADR-079): the provider's page opens inside the app as soon as the country has a
/// checkout. Coming back paid, the country's confirmation can take a moment; until then the Pay button stays away.
/// </summary>
internal static class Payments
{
    private static readonly TimeSpan ConfirmFor = TimeSpan.FromSeconds(120);
    private static string? _paid;
    private static DateTimeOffset _until;

    /// <summary>An application was just sent: say so once, and open its payment when the fee becomes due.</summary>
    public static bool JustSent { get; set; }

    public static bool IsConfirming(string? checkoutUrl) => DateTimeOffset.UtcNow < _until && ApplicationRules.IsConfirming(_paid, checkoutUrl);

    /// <summary>Opens the payment page and waits until the traveller is back, paid or not.</summary>
    public static async Task PayAsync(Page from, HomeApi api, string checkoutUrl)
    {
        string? portal = null;
        try
        {
            portal = (await api.CountryProfilesAsync(CancellationToken.None)).FirstOrDefault(c => c.Country == AppSettings.HomeCountry)?.TravellerPortalUrl;
        }
        catch (Exception e) when (e is HttpRequestException or HomeException or TaskCanceledException)
        {
            // Without it the page still closes by itself after a payment, and with Close.
        }

        if (await ProviderPage.PayAsync(from, checkoutUrl, portal) is { } paid)
        {
            _paid = paid;
            _until = DateTimeOffset.UtcNow + ConfirmFor;
        }
    }

    /// <summary>The checkout of the application just sent, waiting for the country to open it; null when there is none (yet).</summary>
    public static Task<string?> CheckoutOfApplicationAsync(HomeApi api) => PollAsync(async () =>
    {
        var drafts = await api.ApplicationsAsync(CancellationToken.None, quiet: true);
        return (CheckoutDue(drafts), drafts.Any(d => d.Status is "Draft" or "Submitting" or "Submitted"));
    }, seconds: 30);

    /// <summary>ADR-087: the checkout of the entry right a trip waits for, once its identity check passed.</summary>
    public static Task<string?> CheckoutOfEntryRightAsync(HomeApi api, Guid tripId) => PollAsync(async () =>
    {
        var trip = (await api.TripsAsync(CancellationToken.None, quiet: true)).FirstOrDefault(t => t.Id == tripId);
        return (EntryRightDue(trip), trip is { Status: "waitingEntryRight", EntryRight.Status: "requested" or "payment-required" });
    });

    /// <summary>ADR-087: the payment page of the entry right a trip waits for, once the country opened it.</summary>
    public static string? EntryRightDue(TripView? trip) => trip is { Status: "waitingEntryRight", EntryRight: { Status: "payment-required", CheckoutUrl: { } url } } ? url : null;

    public static string? CheckoutDue(IEnumerable<DraftView> drafts) => drafts.FirstOrDefault(d => d is { Status: "PaymentRequired", CheckoutUrl: not null })?.CheckoutUrl;

    private static async Task<string?> PollAsync(Func<Task<(string? Url, bool Open)>> look, int seconds = 8)
    {
        using var _ = Busy.Start();
        Busy.Doing = L.T("app.busy.payment");
        try
        {
            for (var until = DateTimeOffset.UtcNow.AddSeconds(seconds); DateTimeOffset.UtcNow < until; await Task.Delay(500))
            {
                try
                {
                    var (url, open) = await look();
                    if (url is not null || !open)
                    {
                        return url;
                    }
                }
                catch (Exception e) when (e is HttpRequestException or HomeException or TaskCanceledException)
                {
                    // The application was sent; its page shows the Pay button.
                }
            }

            return null;
        }
        finally
        {
            Busy.Doing = null;
        }
    }
}

/// <summary>
/// ADR-037: where the home country seals answers, the app seals them here, so they leave the phone readable only by the
/// destination. Each key is checked against the country roots built into the app (O13).
/// </summary>
internal static class SealedItems
{
    public static async Task<IReadOnlyList<SubmissionItem>> OfAsync(HomeApi api, IReadOnlyList<SubmissionItem> items)
    {
        var keys = await api.AnswerKeysAsync(CancellationToken.None);
        if (!keys.SealedAnswers)
        {
            return items;
        }

        List<SubmissionItem> result = [];
        foreach (var item in items)
        {
            result.Add(keys.Keys.FirstOrDefault(k => k.Country == item.Destination) is { } key
                ? item with { Answers = [], SealedAnswers = Vnti.Contracts.Credentials.SealedAnswers.Seal(item.ProductCode, item.Answers, await PinnedRoots.VerifyAsync(key)) }
                : item);
        }

        return result;
    }
}
