using System.Text.Json;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The traveller's application and its country lines (ADR-049, ADR-051), the same content and actions as the portal's page.
/// It looks again every five seconds while a country works on it or a payment is being confirmed.
/// </summary>
public sealed class ApplicationsPage : LivePage
{
    /// <summary>Nothing more can happen to these, so they cannot be withdrawn.</summary>
    private static readonly HashSet<string> Terminal = ["Granted", "Suspended", "Refused", "Withdrawn", "Revoked", "NotAccepted"];
    private static readonly HashSet<string> Pending = ["Submitting", "Submitted", "InAssessment", "UnderReconsideration", "WaitingForApproval"];

    private readonly HomeApi _api;
    private readonly DeepLinkRouter _router;
    private readonly IServiceProvider _services;
    private readonly VerticalStackLayout _body = new() { Spacing = 14 };
    private IReadOnlyList<CatalogueItem> _catalogue = [];
    private List<AttachmentView> _sent = [];
    private bool _canAdd;
    private bool _showSent;
    private string? _shown;

    public ApplicationsPage(HomeApi api, DeepLinkRouter router, IServiceProvider services)
    {
        _api = api;
        _services = services;
        _router = router;
        Title = L.T("nav.applications");
        Content = Pulled(_body);
    }

    protected override async Task LoadAsync()
    {
        var ct = CancellationToken.None;
        var drafts = _api.ApplicationsAsync(ct);
        var submissions = _api.SubmissionsAsync(ct);
        var catalogue = _api.CatalogueAsync(ct);
        var countries = _api.CountryProfilesAsync(ct);
        var first = _api.FirstApprovalAsync(ct);
        var sent = _api.SentAttachmentsAsync(ct);
        await Task.WhenAll(drafts, submissions, catalogue, countries, first, sent);
        _catalogue = await catalogue;
        _sent = await sent;
        var open = (await submissions).FirstOrDefault(s => s.Open);
        _canAdd = open is { IsDraft: false } && ApplicationRules.Offered(_catalogue, await countries, await first, ApplicationRules.Included(open)).Count > 0;
        _shown = null;
        _showSent = Payments.JustSent;
        Show(await drafts, await submissions);
        await PayWhenDueAsync(await drafts);
    }

    protected override async Task LookAgainAsync()
    {
        var drafts = await _api.ApplicationsAsync(CancellationToken.None, quiet: true);
        Show(drafts, await _api.SubmissionsAsync(CancellationToken.None, quiet: true));
        await PayWhenDueAsync(drafts);
    }

    /// <summary>
    /// Just sent, and the fee was not ready in time to go straight to the payment page: go there when it is. A fee already
    /// due when the page opened stays a button.
    /// </summary>
    private async Task PayWhenDueAsync(IReadOnlyList<DraftView> drafts)
    {
        if (Payments.JustSent && Payments.CheckoutDue(drafts) is { } checkout)
        {
            Payments.JustSent = false;
            await PayAsync(checkout);
        }
        else if (!drafts.Any(d => Pending.Contains(d.Status)))
        {
            Payments.JustSent = false;
        }
    }

    private async Task PayAsync(string checkoutUrl)
    {
        await Payments.PayAsync(this, _api, checkoutUrl);
        await LoadAgainAsync();
    }

    private static bool IsConfirming(DraftView d) => d.Status == "PaymentRequired" && Payments.IsConfirming(d.CheckoutUrl);

    private void Show(IReadOnlyList<DraftView> drafts, IReadOnlyList<SubmissionView> submissions)
    {
        Watch(drafts.Any(d => Pending.Contains(d.Status) || IsConfirming(d)));
        // Drawn again only when something changed, so an open part of the page stays open.
        var state = JsonSerializer.Serialize(new { drafts, submissions, confirming = drafts.Where(IsConfirming).Select(d => d.Id) });
        if (state == _shown)
        {
            return;
        }

        _shown = state;
        List<IView> views = [Ui.Hero(L.T("applications.title"), null, L.T("applications.lead"))];
        // Nothing is "submitted" while its first fee is due: then the draft and its Pay button say what to do.
        if (_showSent && Payments.CheckoutDue(drafts) is null)
        {
            var unanswered = drafts.Any(d => d.Status is "Draft" or "Submitting" or "Submitted");
            views.Add(Ui.Notice(null, L.T(unanswered ? "applications.preparing" : "applications.submitted"), unanswered ? "Chip" : "Success"));
        }

        if (submissions.All(s => !s.Open) || _canAdd)
        {
            views.Add(Ui.Pressed(new Button { Text = L.T(_canAdd ? "applications.addCountries" : "applications.new") }, () => Shell.Current.GoToAsync(AppShell.Apply)));
        }

        if (drafts.Any(d => d.Status == "Granted"))
        {
            views.Add(Ui.Card(
                Ui.Pressed(new Button { Text = L.T("applications.card"), Style = Ui.Style("SecondaryButton") }, () => Shell.Current.GoToAsync(AppShell.Card)),
                Ui.Opening(L.T("applications.walletReset.title"), SettingsPage.LostPhone(this, _api))));
        }

        if (submissions.Count > 0)
        {
            views.Add(Ui.SectionTitle(L.T("applications.submissions")));
            views.Add(Ui.Note(L.T("applications.oneRule")));
            views.AddRange(submissions.Select(Submission));
        }

        var unpaid = submissions.Where(s => s.IsDraft).Select(s => s.Id).ToHashSet();
        views.AddRange(drafts.Select(d => Application(d, unpaid.Contains(d.SubmissionId))));
        if (drafts.Count == 0)
        {
            views.Add(Ui.Empty(L.T("applications.none")));
        }

        _body.Children.Clear();
        foreach (var view in views)
        {
            _body.Children.Add(view);
        }
    }

    /// <summary>The application as a whole: who decides first, each country's line in order, and its renewal.</summary>
    private Border Submission(SubmissionView sub)
    {
        var confirming = sub.Applications.Any(IsConfirming);
        var chips = sub is { Main: { } main, SubStatus: { } detail }
            ? Ui.Chips(Ui.Chip(L.T($"status.main.{main}")), Ui.Chip(confirming ? L.T("pay.confirming") : L.T($"status.sub.{detail}"), Ui.ToneOf(detail)))
            : Ui.Chips(Ui.Chip(L.Status(sub.Status), Ui.ToneOf(sub.Status)));
        var firstName = Countries.Name(sub.FirstApprover);
        List<IView> rows =
        [
            chips,
            new Label { Text = L.T(sub.FirstApproval == "Home" ? "applications.sub.home" : "applications.sub.primary", ("country", firstName)), FontAttributes = FontAttributes.Bold },
            Ui.Note(sub.PaymentMode == "single" ? L.T("applications.sub.single", ("country", firstName)) : string.Empty),
            Ui.Note(L.DateTime(sub.CreatedAt)),
            .. sub.Applications.OrderBy(a => a.Role == "HomeApproval" ? 0 : 1)
                .Select(a => Ui.TitleWithChip(a.Role == "HomeApproval" ? L.T("applications.homeApproval") : Countries.Name(a.Destination), StatusOf(a), Ui.ToneOf(a.Status))),
            Ui.Note(L.T(sub.CardReleasedAt is null ? "applications.sub.cardWaiting" : "applications.sub.card")),
            Ui.Note(sub.ApprovedUntil is { } until ? L.T("applications.sub.approvedUntil", ("country", firstName), ("when", L.Date(until))) : string.Empty),
        ];
        if (sub.IsDraft && !confirming)
        {
            rows.Add(Ui.Notice(L.T("applications.draft.title"), L.T("applications.draft.body"), "Warning"));
            rows.Add(Act("applications.draft.edit", "SecondaryButton", async () =>
            {
                await FlowDraft.Of(sub).SaveAsync();
                await Navigation.PushAsync(_services.GetRequiredService<ApplicationFlowPage>());
            }));
            rows.Add(Act("applications.draft.discard", "DangerButton", () => DiscardAsync(sub)));
        }

        if (sub.Open && ApplicationRules.Renewable(sub, DateTimeOffset.UtcNow) is { Count: > 0 } renewable)
        {
            rows.Add(Renewal(sub, renewable));
        }

        return Ui.Card([.. rows]);
    }

    /// <summary>ADR-083: without an application the menu goes back to the guided steps.</summary>
    private async Task DiscardAsync(SubmissionView sub)
    {
        if (await DisplayAlertAsync(L.T("applications.draft.discard"), L.T("applications.draft.discardBody"), L.T("applications.draft.discard"), L.T("ui.cancel")))
        {
            await _api.DiscardAsync(sub.Id, CancellationToken.None);
            FlowDraft.Forget();
            Payments.JustSent = false;
            Ui.Toast(L.T("applications.draft.discarded"));
            await App.Root.EnterAsync();
        }
    }

    /// <summary>ADR-051 decision 4: the ticked countries decide again on the same answers.</summary>
    private VerticalStackLayout Renewal(SubmissionView sub, IReadOnlyList<DraftView> renewable)
    {
        var boxes = renewable.ToDictionary(a => a.Id, _ => new CheckBox { IsChecked = true });
        var consent = ApplicationFlowPage.Consent();
        var choice = new FormField(null, Ui.Lines(renewable.Select(a => Ui.Tick(boxes[a.Id],
            $"{Countries.Name(a.Destination)} · {(a.Status == "Expired" ? L.Status(a.Status) : L.T("applications.renew.until", ("when", a.ValidUntil is { } until ? L.Date(until) : string.Empty)))}"))),
            required: true, () => boxes.Values.Any(b => b.IsChecked) ? null : L.T("apply.chooseOne"));
        var renew = new Button { Text = L.T("applications.renew.button"), Style = Ui.Style("SecondaryButton") };
        renew.Clicked += async (_, _) => await Ui.RunAsync(this, renew, async () =>
        {
            if (await FormField.CheckAsync(choice, consent))
            {
                await _api.RenewApplicationAsync(sub.Id, [.. boxes.Where(b => b.Value.IsChecked).Select(b => b.Key)], CancellationToken.None);
                await LoadAgainAsync();
            }
        });
        return Ui.Opening(L.T("applications.renew.button"), new VerticalStackLayout { Spacing = 10, Children = { Ui.Note(L.T("applications.renew.lead")), choice, consent, renew } });
    }

    private static string StatusOf(DraftView d) => IsConfirming(d) ? L.T("pay.confirming") : L.Status(d.Status);

    /// <summary>One country's application, with the action it waits for.</summary>
    /// <param name="unpaid">Part of a draft: it is discarded as a whole, not withdrawn country by country.</param>
    private Border Application(DraftView d, bool unpaid)
    {
        var name = Countries.Name(d.Destination);
        var confirming = IsConfirming(d);
        string[] facts =
        [
            d.ApplicationNumber ?? L.T("applications.numberPending"),
            .. d.Expedited ? [L.T("applications.expedited")] : Array.Empty<string>(),
            .. d.Priority ? [L.T("applications.priority")] : Array.Empty<string>(),
            .. d.RenewsDraftId is not null ? [L.T("applications.renewal")] : Array.Empty<string>(),
            L.T("applications.updated", ("when", L.DateTime(d.UpdatedAt))),
        ];
        List<IView> rows =
        [
            Ui.TitleWithChip(d.Role == "HomeApproval" ? $"{L.T("applications.homeApproval")} ({name})" : name, StatusOf(d), Ui.ToneOf(d.Status)),
            Ui.Note($"{d.ProductCode} v{d.ProductVersion}"),
            Ui.Note(string.Join(" · ", facts)),
        ];
        if (d.NextAction is { } next && !confirming)
        {
            rows.Add(new Label { Text = next, FontSize = 14 });
        }

        if (d.DecisionReasonLabel is not null || d.DecisionNote is not null)
        {
            // ADR-063 (walkthrough item 13): the destination's reason and its note to the traveller.
            rows.Add(Ui.Notice(d.DecisionReasonLabel is { } reason ? $"{L.T("applications.decisionReason")} {L.Pick(reason, fallback: d.DecisionReason)}" : null, d.DecisionNote is { } note ? L.T("applications.decisionNote", ("note", note)) : null));
        }

        if (d.Quote is { } quote)
        {
            rows.AddRange(quote.Lines.Select(l => Ui.Row(l.Exempted ? $"{l.Label} ({L.T("quote.exempt")})" : l.Label, L.Money(l.Amount, quote.Currency), muted: l.Exempted)));
            rows.Add(Ui.Row(L.T("applications.total"), L.Money(quote.Total, quote.Currency), bold: true));
        }

        if (_sent.Where(s => s.DraftId == d.Id).ToList() is { Count: > 0 } sent)
        {
            rows.Add(Ui.Opening(L.T("applications.documents"), Ui.Lines(sent.Select(s => Ui.Note(s.SentAt is { } at ? $"{s.FileName} · {L.DateTime(at)}" : s.FileName)))));
        }

        if (d.IdentityCheckUrl is { } check)
        {
            // ADR-034: the destination verifies the traveller in its own provider's session.
            rows.Add(new Label { Text = L.T("applications.identityCheck", ("destination", name)), FontSize = 14 });
            rows.Add(Act("applications.identityCheck.open", null, async () =>
            {
                await ProviderPage.CheckIdentityAsync(this, check);
                await LoadAgainAsync();
            }));
        }

        if (confirming)
        {
            rows.Add(new Label { Text = L.T("pay.confirmingLong"), FontSize = 14 });
        }
        else if (d is { Status: "PaymentRequired", CheckoutUrl: { } checkout })
        {
            var pay = Act("applications.pay", null, () => PayAsync(checkout));
            pay.Text = L.T("applications.pay", ("amount", d.Quote is { } q ? L.Money(q.Total, q.Currency) : string.Empty)).Trim();
            rows.Add(pay);
            rows.Add(Ui.Note(L.T("apply.noRefund")));
        }

        if (d is { Status: "InformationRequested", InformationRequest: { } request })
        {
            rows.Add(new InformationReplyView(this, _api, d, request, LoadAgainAsync));
        }

        if (d.Status == "Refused" && _catalogue.FirstOrDefault(c => c.Destination == d.Destination && c.ProductCode == d.ProductCode)?.Publication.ReconsiderationDays is { } days)
        {
            rows.Add(Reconsideration(d, name, days));
        }

        if (d.Status == "RequiresRelink")
        {
            rows.Add(Ui.Notice(L.T("applications.relink.title"), L.T("applications.relink.body"), "Warning"));
            rows.Add(Act("applications.relink.button", null, async () =>
            {
                await _api.RelinkAsync(d.Id, CancellationToken.None);
                await LoadAgainAsync();
            }));
        }

        if (ApplicationRules.Authorisation(d.CredentialJws) is { } authorisation)
        {
            rows.Add(Ui.Notice(L.T("applications.authorisation", ("number", authorisation.Number)), d.ValidUntil is { } valid ? L.T("applications.validUntil", ("when", L.Date(valid))) : null, "Success"));
            rows.Add(Ui.Opening(L.T("applications.credential"), new Label { Text = authorisation.Claims, FontFamily = "monospace", FontSize = 12, FlowDirection = FlowDirection.LeftToRight }));
        }

        if (d.WalletOffer is { } offer)
        {
            rows.Add(Ui.Note(L.T("applications.wallet.body")));
            rows.Add(Act("applications.wallet.title", "SecondaryButton", () => _router.AddFromOfferAsync(offer, this)));
            rows.Add(Act("applications.wallet.emailCode", "LinkButton", async () =>
            {
                await _api.EmailWalletCodeAsync(d.Id, CancellationToken.None);
                Ui.Toast(L.T("applications.wallet.codeSent"));
            }));
        }

        if (!unpaid && !Terminal.Contains(d.Status) && d.Status is not "Submitting")
        {
            rows.Add(Act("applications.withdraw", "DangerButton", async () =>
            {
                if (await DisplayAlertAsync(L.T("applications.withdraw"), L.T("app.withdraw.body", ("country", name)), L.T("applications.withdraw"), L.T("ui.cancel")))
                {
                    await _api.WithdrawAsync(d.Id, CancellationToken.None);
                    await LoadAgainAsync();
                }
            }));
        }

        return Ui.Card([.. rows]);
    }

    private VerticalStackLayout Reconsideration(DraftView d, string name, int days)
    {
        var grounds = new Editor { HeightRequest = 120, MaxLength = 4000 };
        var field = new FormField(L.T("applications.grounds"), grounds, required: true, () => L.Rules.Filled(grounds.Text));
        var send = Act("applications.requestReconsideration", "SecondaryButton", async () =>
        {
            if (await FormField.CheckAsync(field))
            {
                await _api.ReconsiderAsync(d.Id, grounds.Text.Trim(), CancellationToken.None);
                await LoadAgainAsync();
            }
        });
        return Ui.Opening(L.T("applications.reconsider", ("destination", name), ("days", days)), new VerticalStackLayout { Spacing = 10, Children = { field, send } });
    }

    private Button Act(string text, string? style, Func<Task> run)
    {
        var button = new Button { Text = L.T(text) };
        if (style is not null)
        {
            button.Style = Ui.Style(style);
        }

        button.Clicked += async (_, _) => await Ui.RunAsync(this, button, run);
        return button;
    }
}
