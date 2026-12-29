using Vnti.Wallet.Core.Traveller;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// A provider's page inside the app: the payment page, or a destination's own identity check (ADR-079). The bar shows whose
/// page it is. It closes by itself when the provider sends the traveller back, or with Close.
/// </summary>
internal sealed class ProviderPage : ContentPage
{
    /// <summary>Where the identity check page sends the traveller back; this address is never opened, the app only sees it coming.</summary>
    public const string Return = "https://vnti.invalid/return";

    private readonly TaskCompletionSource<Uri?> _back = new();
    private bool _finished;

    private ProviderPage(string title, Uri address, Func<Uri, bool> isBack)
    {
        Title = title;
        ToolbarItems.Add(new ToolbarItem(L.T("ui.close"), null, () => Finish(null)));
        var host = new Label { Text = address.Host, FontSize = 13, Padding = new Thickness(16, 6), HorizontalTextAlignment = TextAlignment.Center, FlowDirection = FlowDirection.LeftToRight }.Themed(Label.TextColorProperty, "Muted");
        var web = new WebView { Source = address.AbsoluteUri, FlowDirection = FlowDirection.LeftToRight };
        web.Navigating += (_, e) =>
        {
            if (Uri.TryCreate(e.Url, UriKind.Absolute, out var to))
            {
                if (isBack(to))
                {
                    e.Cancel = true;
                    Finish(to);
                }
                else
                {
                    host.Text = to.Host;
                }
            }
        };
        // A form that posts and is answered with a redirect reports only where it arrived.
        web.Navigated += (_, e) =>
        {
            if (Uri.TryCreate(e.Url, UriKind.Absolute, out var at) && isBack(at))
            {
                Finish(at);
            }
        };
        var grid = new Grid { SafeAreaEdges = SafeAreaEdges.All, RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)] };
        grid.Add(host, 0, 0);
        grid.Add(web, 0, 1);
        Content = grid;
    }

    protected override bool OnBackButtonPressed()
    {
        Finish(null);
        return true;
    }

    /// <summary>Opens the payment page. Returns the checkout that was paid, or null when the traveller came back without paying.</summary>
    public static async Task<string?> PayAsync(Page from, string checkoutUrl, string? portalUrl)
    {
        var page = new ProviderPage(L.T("app.pay.title"), new Uri(checkoutUrl), u => PaymentReturn.IsBack(u, checkoutUrl, portalUrl));
        await Ui.OpenOverAsync(from.Navigation, page);
        return await page._back.Task is { } back ? PaymentReturn.Paid(back) : null;
    }

    /// <summary>Opens a destination's identity check. It is done, or not: the application's status says which.</summary>
    public static async Task CheckIdentityAsync(Page from, string address)
    {
        var page = new ProviderPage(L.T("applications.identityCheck.open"), new Uri($"{address}{(address.Contains('?', StringComparison.Ordinal) ? '&' : '?')}return={Uri.EscapeDataString(Return)}"), u => u.Host == new Uri(Return).Host);
        await Ui.OpenOverAsync(from.Navigation, page);
        await page._back.Task;
    }

    private async void Finish(Uri? back)
    {
        // One return address can be reported twice (Navigating, then Navigated), the second time while the page still closes.
        if (_finished)
        {
            return;
        }

        _finished = true;
        await Ui.CloseOverAsync(this);
        _back.TrySetResult(back);
    }
}
