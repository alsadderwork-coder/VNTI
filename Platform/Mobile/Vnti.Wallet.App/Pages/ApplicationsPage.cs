using System.Globalization;
using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>The traveller's applications, one per destination, with the action each one waits for.</summary>
public sealed class ApplicationsPage : ContentPage
{
    private readonly HomeApi _home;
    private readonly DeepLinkRouter _router;
    private readonly VerticalStackLayout _list = new() { Spacing = 12 };
    private readonly VerticalStackLayout _summary = new() { Spacing = 12 };

    public ApplicationsPage(HomeApi home, DeepLinkRouter router)
    {
        _home = home;
        _router = router;
        Title = "Applications";
        var refresh = new RefreshView { Content = new ScrollView { Content = new VerticalStackLayout { Padding = 20, Spacing = 16, Children = { Ui.Heading("Your application"), Ui.Note("You have one application. Add countries to it or renew it; a new application is possible only after it is refused."), _summary, _list } } } };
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
        var submissions = await _home.SubmissionsAsync(CancellationToken.None);
        _summary.Children.Clear();
        if (submissions.FirstOrDefault(x => x.Open) is { } current)
        {
            _summary.Children.Add(Summary(current));
        }

        _list.Children.Clear();
        if (drafts.Count == 0)
        {
            var browse = new Button { Text = "Browse services" };
            browse.Clicked += async (_, _) => await Shell.Current.GoToAsync("//services");
            _list.Children.Add(Ui.Empty("No applications yet. Verify your identity, then choose a service.", browse));
        }

        foreach (var draft in drafts.OrderByDescending(d => d.UpdatedAt))
        {
            var open = new Button { Text = "Open", Style = Ui.Style("SecondaryButton"), HorizontalOptions = LayoutOptions.End };
            open.Clicked += async (_, _) => await Navigation.PushAsync(new ApplicationPage(_home, _router, draft));
            _list.Children.Add(Ui.Card(
                Ui.TitleWithChip(HeadingOf(draft), Label(draft.Status), Ui.ToneOf(draft.Status)),
                new Label { Text = Describe(draft) },
                Ui.Note($"{draft.ProductCode} · {(draft.ApplicationNumber is { } n ? $"Application {n}" : $"Created {draft.CreatedAt.LocalDateTime.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}")}"),
                open));
        }

        await Ui.EnterAsync(_list);
    }

    /// <summary>
    /// ADR-051: the open application: who decides first, each country's line in order, and the two actions on the
    /// application as a whole, adding countries (only they decide) and renewing every granted or expired country.
    /// </summary>
    private Border Summary(SubmissionView sub)
    {
        var first = sub.FirstApproval == "Home" ? $"First approval: {Countries.Name(sub.FirstApprover)} (your home country)" : $"First approval: {Countries.Name(sub.FirstApprover)} (your primary country)";
        var lines = new VerticalStackLayout { Spacing = 6 };
        foreach (var line in sub.Applications.OrderBy(a => a.Role == "HomeApproval" ? 0 : 1).ThenBy(a => a.Destination))
        {
            lines.Children.Add(Ui.TitleWithChip(HeadingOf(line), Label(line.Status), Ui.ToneOf(line.Status)));
        }

        var add = new Button { Text = "Add countries" };
        add.Clicked += async (_, _) => await Shell.Current.GoToAsync("//services/apply");
        List<IView> children =
        [
            Ui.SectionTitle(first),
            Ui.Note(sub.PaymentMode == "single" ? $"Paid once, to {Countries.Name(sub.FirstApprover)}" : "Each country is paid separately"),
            lines,
            Ui.Note(sub.CardReleasedAt is null ? "Your card is issued once every country has decided." : "Your card shows the countries that approved."),
            Ui.Note(sub.ApprovedUntil is { } until ? $"Approved by {Countries.Name(sub.FirstApprover)} until {until.LocalDateTime.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}" : string.Empty),
            add,
        ];

        var renewable = sub.Applications.Where(a => a.Role != "HomeApproval" && a.Status is "Granted" or "Expired").ToList();
        if (renewable.Count > 0)
        {
            var renew = new Button { Text = "Renew all", Style = Ui.Style("SecondaryButton") };
            renew.Clicked += async (_, _) => await Ui.RunAsync(this, renew, async () =>
            {
                var countries = string.Join(", ", renewable.Select(a => Countries.Name(a.Destination)));
                if (await DisplayAlertAsync("Renew all", $"{countries} receive the application again with the same answers and decide again. Your consent covers sending your verified profile, answers and documents. Fees apply as published.", "Renew", "Cancel"))
                {
                    await _home.RenewApplicationAsync(sub.Id, CancellationToken.None);
                    await RefreshAsync();
                }
            });
            children.Add(renew);
        }

        var card = Ui.Card([.. children]);
        return card;
    }

    /// <summary>ADR-049: the home country's own approval is shown as such, not as a destination.</summary>
    internal static string HeadingOf(DraftView draft) => draft.Role == "HomeApproval" ? $"Home approval ({Countries.Name(draft.Destination)})" : Countries.Name(draft.Destination);

    internal static string Label(string status) => status switch
    {
        "WaitingForApproval" => "Waiting",
        "NotForwarded" => "Not sent",
        "PaymentRequired" => "Pay",
        "InAssessment" => "Assessing",
        "InformationRequested" => "Action",
        "UnderReconsideration" => "Reconsidering",
        "RequiresRelink" => "Relink",
        "NotAccepted" => "Not accepted",
        _ => status,
    };

    internal static string Describe(DraftView draft) => draft.Status switch
    {
        "PaymentRequired" => "Payment required",
        "InAssessment" => "Being assessed by the destination",
        "InformationRequested" => "The destination asks for information",
        "Granted" => draft.ValidUntil is { } until ? $"Granted, valid until {until.LocalDateTime:d MMM yyyy}" : "Granted",
        "Refused" => "Refused",
        "UnderReconsideration" => "Under reconsideration",
        "RequiresRelink" => "Link your new passport to keep this authorisation",
        "WaitingForApproval" or "NotForwarded" => draft.NextAction ?? (draft.Status == "NotForwarded" ? "Not sent" : "Waiting for the first country to approve"),
        _ => draft.Status,
    };
}

/// <summary>One application: pay, answer an information request, withdraw, ask for reconsideration, or add the grant to the wallet.</summary>
public sealed class ApplicationPage : ContentPage
{
    public ApplicationPage(HomeApi home, DeepLinkRouter router, DraftView draft)
    {
        Title = ApplicationsPage.HeadingOf(draft);
        var stack = new VerticalStackLayout { Spacing = 12, Padding = 20 };
        stack.Children.Add(Ui.Hero(ApplicationsPage.HeadingOf(draft), draft.ProductCode, draft.ApplicationNumber is { } number ? $"Application {number}" : null));
        stack.Children.Add(Ui.TitleWithChip(ApplicationsPage.Describe(draft), ApplicationsPage.Label(draft.Status), Ui.ToneOf(draft.Status)));
        if (draft.Priority || draft.RenewsDraftId is not null)
        {
            stack.Children.Add(Ui.Note(string.Join(" · ", new[] { draft.Priority ? "Priority among your applications" : null, draft.RenewsDraftId is not null ? "Renewal" : null }.OfType<string>())));
        }

        if (draft.NextAction is { } next)
        {
            stack.Children.Add(Ui.Note(next));
        }

        // ADR-063 (walkthrough item 13): the destination's reason and its note to the traveller.
        if (draft.DecisionReasonLabel is { Count: > 0 } label)
        {
            var language = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            stack.Children.Add(Ui.Note($"Reason: {(label.TryGetValue(language, out var text) ? text : label.GetValueOrDefault("en") ?? draft.DecisionReason)}"));
        }

        if (draft.DecisionNote is { } note)
        {
            stack.Children.Add(Ui.Note($"Note from the destination: {note}"));
        }

        if (draft.Quote is { } quote)
        {
            var fees = new List<IView> { Ui.SectionTitle("Fees") };
            fees.AddRange(quote.Lines.Select(line => (IView)Ui.Row(line.Exempted ? $"{line.Label} (exempted)" : line.Label, $"{line.Amount.ToString("0.00", CultureInfo.InvariantCulture)} {quote.Currency}", muted: line.Exempted)));
            fees.Add(Ui.Row("Total", $"{quote.Total.ToString("0.00", CultureInfo.InvariantCulture)} {quote.Currency}", bold: true));
            stack.Children.Add(Ui.Card([.. fees]));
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
            var code = new Button { Text = "E-mail me a code for another device", Style = Ui.Style("LinkButton") };
            code.Clicked += async (_, _) => await Ui.RunAsync(this, code, async () =>
            {
                await home.EmailWalletCodeAsync(draft.Id, CancellationToken.None);
                await DisplayAlertAsync("Code sent", "Enter the e-mailed code in the wallet that scans this offer.", "OK");
            });
            stack.Children.Add(add);
            stack.Children.Add(code);
        }

        if (draft.Status is "Granted" or "Expired" && draft.Role != "HomeApproval")
        {
            var renew = new Button { Text = "Renew (same answers)", Style = Ui.Style("SecondaryButton") };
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
            var reconsider = new Button { Text = "Ask for reconsideration", Style = Ui.Style("SecondaryButton") };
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
            var withdraw = new Button { Text = "Withdraw application", Style = Ui.Style("DangerButton") };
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
