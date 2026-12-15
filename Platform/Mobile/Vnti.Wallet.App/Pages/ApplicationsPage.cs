using System.Globalization;
using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>The traveller's applications, one per destination, with the action each one waits for.</summary>
public sealed class ApplicationsPage : ContentPage
{
    private readonly HomeApi _home;
    private readonly DeepLinkRouter _router;
    private readonly VerticalStackLayout _list = new() { Spacing = 12 };

    public ApplicationsPage(HomeApi home, DeepLinkRouter router)
    {
        _home = home;
        _router = router;
        Title = "Applications";
        var refresh = new RefreshView { Content = new ScrollView { Content = new VerticalStackLayout { Padding = 20, Children = { _list } } } };
        refresh.Refreshing += async (_, _) =>
        {
            await Ui.RunAsync(this, null, RefreshAsync);
            refresh.IsRefreshing = false;
        };
        Content = refresh;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Ui.RunAsync(this, null, RefreshAsync);
    }

    private async Task RefreshAsync()
    {
        var drafts = await _home.ApplicationsAsync(CancellationToken.None);
        _list.Children.Clear();
        if (drafts.Count == 0)
        {
            _list.Children.Add(Ui.Note("No applications yet. Verify your identity, then apply."));
        }

        foreach (var draft in drafts.OrderByDescending(d => d.UpdatedAt))
        {
            var open = new Button { Text = "Open", HorizontalOptions = LayoutOptions.End };
            open.Clicked += async (_, _) => await Navigation.PushAsync(new ApplicationPage(_home, _router, draft));
            _list.Children.Add(Ui.Card(
                new Label { Text = $"{draft.Destination} · {draft.ProductCode}", FontAttributes = FontAttributes.Bold },
                new Label { Text = Describe(draft) },
                Ui.Note(draft.ApplicationNumber is { } n ? $"Application {n}" : $"Created {draft.CreatedAt.LocalDateTime.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}"),
                open));
        }
    }

    internal static string Describe(DraftView draft) => draft.Status switch
    {
        "PaymentRequired" => "Payment required",
        "InAssessment" => "Being assessed by the destination",
        "InformationRequested" => "The destination asks for information",
        "Granted" => draft.ValidUntil is { } until ? $"Granted, valid until {until.LocalDateTime:d MMM yyyy}" : "Granted",
        "Refused" => "Refused",
        "UnderReconsideration" => "Under reconsideration",
        "RequiresRelink" => "Link your new passport to keep this authorisation",
        _ => draft.Status,
    };
}

/// <summary>One application: pay, answer an information request, withdraw, ask for reconsideration, or add the grant to the wallet.</summary>
public sealed class ApplicationPage : ContentPage
{
    public ApplicationPage(HomeApi home, DeepLinkRouter router, DraftView draft)
    {
        Title = draft.Destination;
        var stack = new VerticalStackLayout { Spacing = 12, Padding = 20 };
        stack.Children.Add(Ui.Heading($"{draft.Destination} · {draft.ProductCode}"));
        stack.Children.Add(new Label { Text = ApplicationsPage.Describe(draft) });
        if (draft.Priority || draft.RenewsDraftId is not null)
        {
            stack.Children.Add(Ui.Note(string.Join(" · ", new[] { draft.Priority ? "Priority among your applications" : null, draft.RenewsDraftId is not null ? "Renewal" : null }.OfType<string>())));
        }

        if (draft.NextAction is { } next)
        {
            stack.Children.Add(Ui.Note(next));
        }

        if (draft.Quote is { } quote)
        {
            foreach (var line in quote.Lines)
            {
                stack.Children.Add(Ui.Note($"{line.Label}: {line.Amount.ToString("0.00", CultureInfo.InvariantCulture)} {quote.Currency}{(line.Exempted ? " (exempted)" : string.Empty)}"));
            }

            stack.Children.Add(new Label { Text = $"Total {quote.Total.ToString("0.00", CultureInfo.InvariantCulture)} {quote.Currency}", FontAttributes = FontAttributes.Bold });
        }

        if (draft.IdentityCheckUrl is { } identityCheck)
        {
            // ADR-034: the destination verifies the traveller in its own provider's session.
            var verify = new Button { Text = $"Verify my identity for {draft.Destination}" };
            verify.Clicked += async (_, _) => await Ui.RunAsync(this, verify, () => Browser.Default.OpenAsync(new Uri(identityCheck), BrowserLaunchMode.SystemPreferred));
            stack.Children.Add(verify);
        }

        if (draft.Status == "PaymentRequired" && draft.CheckoutUrl is { } checkout)
        {
            var pay = new Button { Text = "Pay" };
            pay.Clicked += async (_, _) => await Ui.RunAsync(this, pay, () => Browser.Default.OpenAsync(new Uri(checkout), BrowserLaunchMode.SystemPreferred));
            stack.Children.Add(pay);
            stack.Children.Add(Ui.Note("Payment opens the payment provider's page. Come back and pull down on Applications to refresh."));
        }

        if (draft.InformationRequest is { } rfi)
        {
            var answer = new Editor { Placeholder = "Your answer", HeightRequest = 120 };
            var send = new Button { Text = "Send answer" };
            send.Clicked += async (_, _) => await Ui.RunAsync(this, send, async () =>
            {
                await home.RespondAsync(draft.Id, rfi.Id, answer.Text?.Trim() ?? string.Empty, CancellationToken.None);
                await Navigation.PopAsync();
            });
            stack.Children.Add(Ui.Card(new Label { Text = rfi.Question }, Ui.Note($"Answer by {rfi.RespondBy.LocalDateTime:d MMM yyyy HH:mm}"), answer, send));
        }

        if (draft.WalletOffer is { } offer)
        {
            var add = new Button { Text = "Add to wallet" };
            add.Clicked += async (_, _) => await Ui.RunAsync(this, add, () => router.AddFromOfferAsync(offer, this));
            var code = new Button { Text = "E-mail me a code for another device", BackgroundColor = Colors.Transparent, TextColor = Colors.DarkBlue };
            code.Clicked += async (_, _) => await Ui.RunAsync(this, code, async () =>
            {
                await home.EmailWalletCodeAsync(draft.Id, CancellationToken.None);
                await DisplayAlertAsync("Code sent", "Enter the e-mailed code in the wallet that scans this offer.", "OK");
            });
            stack.Children.Add(add);
            stack.Children.Add(code);
        }

        if (draft.Status is "Granted" or "Expired")
        {
            var renew = new Button { Text = "Renew (same answers)" };
            renew.Clicked += async (_, _) => await Ui.RunAsync(this, renew, async () =>
            {
                if (await DisplayAlertAsync("Renew", $"A new application with the same answers goes to {draft.Destination}, which decides it again. Your consent covers sending your verified profile and answers. Fees apply as published.", "Renew", "Cancel"))
                {
                    await home.RenewAsync(draft.Id, CancellationToken.None);
                    await Navigation.PopAsync();
                }
            });
            stack.Children.Add(renew);
        }

        if (draft.Status == "Refused")
        {
            var reconsider = new Button { Text = "Ask for reconsideration" };
            reconsider.Clicked += async (_, _) => await Ui.RunAsync(this, reconsider, async () =>
            {
                var grounds = await DisplayPromptAsync("Reconsideration", "Why should the destination reconsider?", "Send", "Cancel", maxLength: 2000);
                if (!string.IsNullOrWhiteSpace(grounds))
                {
                    await home.ReconsiderAsync(draft.Id, grounds.Trim(), CancellationToken.None);
                    await Navigation.PopAsync();
                }
            });
            stack.Children.Add(reconsider);
        }

        if (draft.Status is "PaymentRequired" or "InAssessment" or "InformationRequested" or "Submitted")
        {
            var withdraw = new Button { Text = "Withdraw application", BackgroundColor = Colors.Transparent, TextColor = Colors.DarkRed };
            withdraw.Clicked += async (_, _) => await Ui.RunAsync(this, withdraw, async () =>
            {
                if (await DisplayAlertAsync("Withdraw", "The destination stops assessing this application. Fees already paid follow the destination's rules.", "Withdraw", "Keep"))
                {
                    await home.WithdrawAsync(draft.Id, CancellationToken.None);
                    await Navigation.PopAsync();
                }
            });
            stack.Children.Add(withdraw);
        }

        Content = new ScrollView { Content = stack };
    }
}
