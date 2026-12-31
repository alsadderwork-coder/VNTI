using System.Text.Json;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// One application (ADR-049, ADR-051, ADR-088): its status, then each country once as a closed line, the first approval
/// first (ADR-089). A line opens when it is pressed, and by itself when it waits for the traveller; it holds the same content
/// and actions as the portal's. It looks again every five seconds while a country works on it or a payment is
/// being confirmed.
/// </summary>
internal sealed class ApplicationPage : LivePage
{
    /// <summary>Nothing more can happen to these, so they cannot be withdrawn.</summary>
    private static readonly HashSet<string> Terminal = ["Granted", "Suspended", "Refused", "Withdrawn", "Revoked", "NotAccepted"];
    private static readonly HashSet<string> Pending = ["Submitting", "Submitted", "InAssessment", "Resubmitted", "UnderReconsideration", "WaitingForApproval"];

    private readonly HomeApi _api;
    private readonly DeepLinkRouter _router;
    private readonly IServiceProvider _services;
    private readonly Guid _id;
    private readonly VerticalStackLayout _body = new() { Spacing = 14 };
    private IReadOnlyList<CatalogueItem> _catalogue = [];
    private List<AttachmentView> _sent = [];
    private ProfileView? _profile;
    private ProfileView? _answer;
    /// <summary>The lines the traveller opened or closed; they stay so when the page is drawn again.</summary>
    private readonly Dictionary<string, bool> _lines = [];
    private bool _showSent;
    private bool? _canAdd;
    private SharedTerms? _terms;
    private string? _shown;

    public ApplicationPage(IServiceProvider services, Guid id)
    {
        _services = services;
        _api = services.GetRequiredService<HomeApi>();
        _router = services.GetRequiredService<DeepLinkRouter>();
        _id = id;
        Title = L.T("applications.one");
        Content = Pulled(_body);
    }

    protected override async Task LoadAsync()
    {
        var ct = CancellationToken.None;
        var submissions = _api.SubmissionsAsync(ct);
        var catalogue = _api.CatalogueAsync(ct);
        var sent = _api.SentAttachmentsAsync(ct);
        var countries = _api.CountryProfilesAsync(ct);
        var first = _api.FirstApprovalAsync(ct);
        await Task.WhenAll(submissions, catalogue, sent, countries, first);
        _catalogue = await catalogue;
        _sent = await sent;
        var one = (await submissions).FirstOrDefault(s => s.Id == _id);
        // Only a renewal needs the profile here (ADR-086).
        var renews = one is { Open: true } && ApplicationRules.Renewable(one, DateTimeOffset.UtcNow).Count > 0;
        _profile = renews ? await _api.ProfileAsync(ct) : null;
        _terms = renews ? (await _api.SharedContentAsync(ct))?.Content.Terms : null;
        _canAdd = ApplicationRules.CanAddCountry(_catalogue, await countries, await first, one);
        _shown = null;
        _showSent = Payments.JustSent;
        await ShowAsync(one);
    }

    protected override async Task LookAgainAsync() => await ShowAsync((await _api.SubmissionsAsync(CancellationToken.None, quiet: true)).FirstOrDefault(s => s.Id == _id));

    private async Task ShowAsync(SubmissionView? sub)
    {
        if (sub is null)
        {
            // Discarded meanwhile, here or on the web.
            await Navigation.PopAsync();
            return;
        }

        Show(sub);
        await PayWhenDueAsync(sub.Applications);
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

    internal static bool IsConfirming(DraftView d) => d.Status == "PaymentRequired" && Payments.IsConfirming(d.CheckoutUrl);

    /// <summary>A country works on it or a payment is being confirmed, so it is looked at again.</summary>
    internal static bool Moves(SubmissionView sub) => sub.Applications.Any(d => Pending.Contains(d.Status) || IsConfirming(d));

    /// <summary>The application's own status, in one word.</summary>
    internal static (string Text, string Tone) StatusOf(SubmissionView sub) => sub.Applications.Any(IsConfirming) ? (L.T("pay.confirming"), "Chip")
        : sub.SubStatus is { } detail ? (L.T($"status.sub.{detail}"), Ui.ToneOf(detail)) : (L.Status(sub.Status), Ui.ToneOf(sub.Status));

    private void Show(SubmissionView sub)
    {
        Watch(Moves(sub));
        // Drawn again only when something changed, so an open part of the page stays open.
        var state = JsonSerializer.Serialize(new { sub, confirming = sub.Applications.Where(IsConfirming).Select(d => d.Id) });
        if (state == _shown)
        {
            return;
        }

        _shown = state;
        List<IView> views = [];
        // Nothing is "submitted" while its first fee is due: then the draft and its Pay button say what to do.
        if (_showSent && Payments.CheckoutDue(sub.Applications) is null)
        {
            var unanswered = sub.Applications.Any(d => d.Status is "Draft" or "Submitting" or "Submitted");
            views.Add(Ui.Notice(null, L.T(unanswered ? "applications.preparing" : "applications.submitted"), unanswered ? "Chip" : "Success"));
        }

        views.AddRange(Changes(sub));
        views.Add(Whole(sub));
        views.AddRange(sub.Applications.OrderBy(a => a.Role == "HomeApproval" ? 0 : 1).Select(d => Application(d, sub.IsDraft)));
        views.AddRange(Next(sub));
        _body.Children.Clear();
        foreach (var view in views)
        {
            _body.Children.Add(view);
        }
    }

    /// <summary>ADR-098: what comes next for the open application: another country, and the day its renewal opens.</summary>
    private IEnumerable<IView> Next(SubmissionView sub)
    {
        if (_canAdd == true)
        {
            yield return Ui.Pressed(new Button { Text = L.T("applications.addCountry"), Style = Ui.Style("SecondaryButton") }, () => Navigation.PushAsync(_services.GetRequiredService<ApplyPage>()));
        }
        else if (_canAdd == false)
        {
            yield return Ui.Note(L.T("applications.allCountries"));
        }

        if (ApplicationRules.RenewalOpens(sub, DateTimeOffset.UtcNow) is { } opens)
        {
            yield return Ui.Note(L.T("applications.renewFrom", ("when", L.EndDate(opens))));
        }
    }

    /// <summary>ADR-094: what a country did with an approval it had given, in the same words as on the portal.</summary>
    internal static IEnumerable<IView> Changes(SubmissionView sub) => ApplicationRules.ApprovalChanges(sub).Select(c =>
    {
        var country = ("country", (object?)Countries.Name(c.Line.Destination));
        var text = c is { Kind: "suspended", Line.SuspendedUntil: { } until } ? L.T("applications.approval.suspendedUntil", country, ("when", L.Date(until))) : L.T($"applications.approval.{c.Kind}", country);
        return Ui.Notice(null, text, c.Kind == "reinstated" ? "Success" : "Danger");
    });

    /// <summary>A line opens again by itself when the country asks a new question.</summary>
    private static string LineKey(DraftView d) => $"{d.Id}:{(d.Status == "InformationRequested" ? d.InformationRequest?.Id : null)}";

    /// <summary>The application as a whole: who decides first, what it waits for, and its renewal.</summary>
    private Border Whole(SubmissionView sub)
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
            Ui.Note(L.DateTime(sub.CreatedAt)),
            Ui.Note(sub.ApprovedUntil is { } until ? L.T("applications.sub.approvedUntil", ("country", firstName), ("when", L.EndDate(until))) : string.Empty),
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

        if (sub.Open && ApplicationRules.Renewable(sub, DateTimeOffset.UtcNow) is { Count: > 0 } renewable && _profile is { } profile)
        {
            rows.Add(Renewal(sub, renewable, profile));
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

    /// <summary>ADR-051 decision 4: the ticked countries decide again on the same answers, after a new identity check (ADR-086).</summary>
    private VerticalStackLayout Renewal(SubmissionView sub, IReadOnlyList<DraftView> renewable, ProfileView profile)
    {
        if (profile.IdentityCheckDue)
        {
            var steps = new VerticalStackLayout { Spacing = 10, Children = { Ui.Note(L.T("applications.renew.identity")) } };
            foreach (var news in IdentitySection.News(profile, _answer))
            {
                steps.Children.Add(news);
            }

            if (ApplicationRules.CanCheckIdentity(profile))
            {
                steps.Children.Add(new IdentitySection(this, _api, _services.GetRequiredService<IPassportChipReader>(), _services.GetRequiredService<IIdentityCapture>(), profile, CheckedAsync));
            }

            return Ui.Opening(L.T("applications.renew.button"), steps, open: _answer is not null);
        }

        var boxes = renewable.ToDictionary(a => a.Id, _ => new CheckBox { IsChecked = true });
        var consent = new Consent(this, _api, _terms);
        var choice = new FormField(null, Ui.Lines(renewable.Select(a => Ui.Tick(boxes[a.Id],
            $"{Countries.Name(a.Destination)} · {(a.Status == "Expired" ? L.Status(a.Status) : L.T("applications.renew.until", ("when", a.ValidUntil is { } until ? L.EndDate(until) : string.Empty)))}"))),
            required: true, () => boxes.Values.Any(b => b.IsChecked) ? null : L.T("apply.chooseOne"));
        var renew = new Button { Text = L.T("applications.renew.button"), Style = Ui.Style("SecondaryButton") };
        renew.Clicked += async (_, _) => await Ui.RunAsync(this, renew, async () =>
        {
            if (await FormField.CheckAsync(choice, consent.Field)
                && await consent.SendAsync(this, version => _api.RenewApplicationAsync(sub.Id, [.. boxes.Where(b => b.Value.IsChecked).Select(b => b.Key)], version, CancellationToken.None)))
            {
                await LoadAgainAsync();
            }
        });
        return Ui.Opening(L.T("applications.renew.button"), new VerticalStackLayout { Spacing = 10, Children = { Ui.Note(L.T("applications.renew.lead")), choice, consent.Field, renew } }, open: _answer is not null);
    }

    /// <summary>After the identity check for a renewal: on to the countries to renew, or what did not pass.</summary>
    private async Task CheckedAsync(ProfileView profile)
    {
        _answer = profile;
        try
        {
            await LoadAgainAsync();
        }
        finally
        {
            _answer = null;
        }
    }

    internal static string StatusOf(DraftView d) => IsConfirming(d) ? L.T("pay.confirming") : L.Status(d.Status);

    /// <summary>The traveller has something to do here, so the line is open by itself.</summary>
    private static bool NeedsTraveller(DraftView d) =>
        d.IdentityCheckUrl is not null || d.Status is "InformationRequested" or "RequiresRelink" || (d is { Status: "PaymentRequired", CheckoutUrl: not null } && !IsConfirming(d));

    /// <summary>One country's application as a line that opens, with the action it waits for.</summary>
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
            Ui.Note(string.Join(" · ", facts)),
        ];
        if (d is { Status: "Granted", Role: not "HomeApproval" })
        {
            rows.Add(Ui.Pressed(new Button { Text = L.T("trips.new"), Style = Ui.Style("SecondaryButton") }, () => Navigation.PushAsync(new NewTripPage(_services, d.Id))));
        }

        if (d.NextAction is { } next && !confirming)
        {
            rows.Add(new Label { Text = next, FontSize = 14 });
        }

        if (d.DecisionReasonLabel is not null || d.DecisionNote is not null)
        {
            // ADR-063 (walkthrough item 13): the destination's reason and its note to the traveller.
            rows.Add(Ui.Notice(d.DecisionReasonLabel is { } reason ? $"{L.T("applications.decisionReason")} {L.Pick(reason, fallback: d.DecisionReason)}" : null, d.DecisionNote is { } note ? L.T("applications.decisionNote", ("note", note)) : null));
        }

        // A country that charges nothing has no fee to show.
        if (d.Quote is { Total: > 0 } quote)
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
            rows.Add(new InformationReplyView(this, _api, d, request, async already =>
            {
                Ui.Toast(L.T(already ? "applications.answerSentAlready" : "applications.answerSent", ("country", name)));
                await LoadAgainAsync();
            }));
        }
        else if (d.InformationAnswer is { } answer)
        {
            rows.Add(InformationReplyView.Sent(answer));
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
            rows.Add(Ui.Notice(L.T("applications.authorisation", ("number", authorisation.Number)), d.ValidUntil is { } valid ? L.T("applications.validUntil", ("when", L.EndDate(valid))) : null, "Success"));
            rows.Add(Ui.Opening(L.T("applications.credential"), new Label { Text = authorisation.Claims, FontFamily = "monospace", FontSize = 12, FlowDirection = FlowDirection.LeftToRight }));
        }

        if (d.WalletOffer is { } offer)
        {
            rows.Add(Act("applications.wallet.title", "SecondaryButton", () => _router.AddFromOfferAsync(offer, this, () => _api.EmailWalletCodeAsync(d.Id, CancellationToken.None))));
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

        var title = Ui.TitleWithChip(d.Role == "HomeApproval" ? $"{L.T("applications.homeApproval")} ({name})" : name, StatusOf(d), Ui.ToneOf(d.Status));
        return Ui.Card(Ui.Opening(title, Ui.Lines(rows), _lines.GetValueOrDefault(LineKey(d), NeedsTraveller(d)), open => _lines[LineKey(d)] = open));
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
