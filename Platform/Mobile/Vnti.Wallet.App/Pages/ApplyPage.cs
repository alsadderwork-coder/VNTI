namespace Vnti.Wallet.App.Pages;

/// <summary>
/// Adds countries to the traveller's one open application (ADR-051 decision 3), as the portal's page does; only the added
/// countries decide. A new application goes through the guided steps. No fee is shown while choosing (ADR-074), and
/// documents come from the profile (ADR-063).
/// </summary>
public sealed class ApplyPage : LivePage
{
    private readonly HomeApi _api;
    private readonly IServiceProvider _services;
    private readonly VerticalStackLayout _body = new() { Spacing = 14 };

    public ApplyPage(HomeApi api, IServiceProvider services)
    {
        _api = api;
        _services = services;
        Title = L.T("nav.apply");
        Content = Ui.Page(_body);
    }

    protected override async Task LoadAsync()
    {
        var ct = CancellationToken.None;
        var submissions = _api.SubmissionsAsync(ct);
        var catalogue = _api.CatalogueAsync(ct);
        var countries = _api.CountryProfilesAsync(ct);
        var first = _api.FirstApprovalAsync(ct);
        var profile = _api.ProfileAsync(ct);
        var uploads = _api.AttachmentsAsync(ct);
        await Task.WhenAll(submissions, catalogue, countries, first, profile, uploads);
        _body.Children.Clear();
        if ((await submissions).FirstOrDefault(s => s.Open) is not { IsDraft: false } open)
        {
            _body.Children.Add(Ui.Hero(L.T("flow.title"), null, L.T("flow.lead")));
            if ((await submissions).Any(s => s.IsDraft))
            {
                _body.Children.Add(Ui.Notice(null, L.T("applications.draft.replaces"), "Warning"));
            }

            _body.Children.Add(Ui.Pressed(new Button { Text = L.T("applications.new") }, () => Navigation.PushAsync(_services.GetRequiredService<ApplicationFlowPage>())));
            return;
        }

        var included = ApplicationRules.Included(open);
        var offered = ApplicationRules.Offered(await catalogue, await countries, await first, included);
        if (offered.Count == 0)
        {
            _body.Children.Add(Ui.Empty(L.T("applications.allCountries"), Ui.Pressed(new Button { Text = L.T("applications.title") }, () => Shell.Current.GoToAsync(AppShell.Applications))));
            return;
        }

        foreach (var view in Views(open, included, offered, await countries, await first, await profile, await uploads))
        {
            _body.Children.Add(view);
        }
    }

    private List<IView> Views(SubmissionView open, IReadOnlyList<string> included, IReadOnlyList<CatalogueItem> offered, IReadOnlyList<CountryProfileView> countries, FirstApprovalPreview first, ProfileView profile, IReadOnlyList<AttachmentView> uploads)
    {
        var needsCheck = first.NeedsInPersonCheck?.ToHashSet() ?? [];
        var ready = profile.Status == "Active";
        List<IView> views =
        [
            Ui.Hero(L.T("apply.amend.title"), null, L.T("apply.amend.lead")),
            Ui.Notice(L.T("apply.amend.note", ("country", Countries.Name(open.FirstApprover))), included.Count == 0 ? null : L.T("apply.amend.included", ("countries", L.Join(included.Select(Countries.Name))))),
        ];
        if (!ready)
        {
            views.Add(Ui.Notice(L.T("apply.notReady.title"), $"{L.T("apply.notReady.before")} {L.T("apply.notReady.link")} {L.T("apply.notReady.after")}", "Danger"));
            views.Add(ToProfile());
        }

        if (needsCheck.Count > 0)
        {
            views.Add(Ui.Notice(L.T("apply.inPerson.title"), L.T("apply.inPerson.some", ("countries", L.Join(needsCheck.Select(Countries.Name)))), "Warning"));
        }

        if (countries.Where(c => c.Participation == "lanesOnly").ToList() is { Count: > 0 } lanes)
        {
            views.Add(Ui.Notice(L.T("apply.lanesOnly.title"), string.Join("\n", lanes.Select(c => c.FastTrackLanes is { } where ? $"{Countries.Name(c.Country)}: {where}" : Countries.Name(c.Country)))));
        }

        var held = profile.Documents.Where(d => d.Status == "Active").Select(d => d.DocumentType).ToHashSet();
        var rows = offered.Select(i => new Row(this, i, !needsCheck.Contains(i.Destination), held, ApplicationRules.Nationality(profile))).ToList();
        if (rows.Count > 1)
        {
            views.Add(new HorizontalStackLayout { Spacing = 8, Children = { Choice("apply.selectAll", true), Choice("apply.clearAll", false) } });
            views.Add(Ui.Note(L.T("apply.selectAllNote")));
        }

        views.AddRange(rows.Select(r => r.View));

        var consent = ApplicationFlowPage.Consent();
        var problem = new VerticalStackLayout { Spacing = 8 };
        var submit = new Button();
        IReadOnlyList<Row> Chosen() => [.. rows.Where(r => r.Selected.IsChecked)];
        void Follow()
        {
            var chosen = Chosen();
            var missing = Missing(chosen, countries, uploads);
            problem.Children.Clear();
            if (missing.Count > 0)
            {
                problem.Children.Add(Ui.Notice(L.T("apply.docs.missing"), string.Join("\n", missing), "Danger"));
                problem.Children.Add(ToProfile("apply.docs.toProfile"));
            }

            if (chosen.Any(r => r.Item.Publication.Fees.Count > 0))
            {
                problem.Children.Add(new Label { Text = L.T("apply.noRefund"), FontAttributes = FontAttributes.Bold, FontSize = 14 });
            }

            submit.Text = chosen.Count switch { 0 => L.T("apply.submitNone"), 1 => L.T("apply.submitOne"), var n => L.T("apply.submitMany", ("count", n)) };
            submit.IsEnabled = chosen.Count > 0 && ready && missing.Count == 0;
        }

        foreach (var row in rows)
        {
            row.Selected.CheckedChanged += (_, _) =>
            {
                Typed = true;
                Follow();
            };
        }

        Follow();
        submit.Clicked += async (_, _) =>
        {
            await Ui.RunAsync(this, submit, () => SubmitAsync(open, Chosen(), consent));
            // The button's state follows the page again after the request.
            Follow();
        };
        views.AddRange([Ui.Card(consent, problem), submit]);
        return views;

        Button Choice(string text, bool ticked)
        {
            var button = new Button { Text = L.T(text), Style = Ui.Style("LinkButton") };
            button.Clicked += (_, _) =>
            {
                foreach (var row in rows.Where(r => r.Selected.IsEnabled))
                {
                    row.Selected.IsChecked = ticked;
                }
            };
            return button;
        }
    }

    /// <summary>The required documents of the chosen countries that the profile does not hold, by name.</summary>
    private static List<string> Missing(IReadOnlyList<Row> chosen, IReadOnlyList<CountryProfileView> countries, IReadOnlyList<AttachmentView> uploads)
    {
        var held = uploads.Where(u => u.Destination == "*").Select(u => u.RequirementCode).ToHashSet();
        return [.. ApplicationRules.Documents(chosen.Select(r => r.Item), chosen.Select(r => r.Item.Destination).ToHashSet(), ApplicationRules.WithheldBy(countries, AppSettings.HomeCountry))
            .Where(d => d.Required && !held.Contains(d.Code)).Select(DocumentsSection.NameOf)];
    }

    private static Button ToProfile(string text = "nav.profile") =>
        Ui.Pressed(new Button { Text = L.T(text), Style = Ui.Style("SecondaryButton") }, () => Shell.Current.GoToAsync(AppShell.Profile));

    private async Task SubmitAsync(SubmissionView open, IReadOnlyList<Row> chosen, FormField consent)
    {
        if (!await FormField.CheckAsync([.. chosen.SelectMany(r => r.Answers.Fields), consent]))
        {
            return;
        }

        var items = chosen.Select(r => new SubmissionItem(r.Item.Destination, r.Item.ProductCode, r.Expedite.IsChecked, r.Answers.Answers, r.Priority.IsChecked, TravelDocument: r.TravelDocument.Value ?? "P")).ToList();
        await _api.AddCountriesAsync(open.Id, await SealedItems.OfAsync(_api, items), CancellationToken.None);
        Typed = false;
        Payments.JustSent = true;
        ApplicationsPage.OpenCurrent = true;
        if (await Payments.CheckoutOfApplicationAsync(_api) is { } checkout)
        {
            Payments.JustSent = false;
            await Payments.PayAsync(this, _api, checkout);
        }

        await Shell.Current.GoToAsync(AppShell.Applications);
    }

    /// <summary>One country: its facts, and once it is chosen, what it asks.</summary>
    private sealed class Row
    {
        public Row(Page page, CatalogueItem item, bool open, IReadOnlySet<string> heldDocuments, string? nationality)
        {
            Item = item;
            var p = item.Publication;
            Selected.IsEnabled = open;
            SemanticProperties.SetDescription(Selected, $"{Countries.Name(item.Destination)}: {item.Name}");
            List<string> documents = [.. (p.TravelDocuments is { Count: > 0 } accepted ? accepted : ["P"]).Where(heldDocuments.Contains)];
            TravelDocument = new ChoiceBox([.. documents.Select(d => new Choice(d, L.T(d == "ID" ? "apply.travelDocument.id" : "apply.travelDocument.passport")))], documents.FirstOrDefault());
            Answers = AnswerFields.Of(p, nationality);
            var target = Ui.Note(string.Empty);
            void ShowTarget()
            {
                var hours = Expedite.IsChecked ? p.Targets?.ExpeditedHours : p.Targets?.StandardHours;
                target.Text = hours is { } h ? L.T("apply.target", ("hours", h)) : string.Empty;
                target.IsVisible = hours is not null;
            }

            Expedite.CheckedChanged += (_, _) => ShowTarget();
            ShowTarget();
            var more = new VerticalStackLayout { Spacing = 12, IsVisible = false };
            if (documents.Count > 1)
            {
                more.Children.Add(FormField.Choice(L.T("apply.travelDocument"), TravelDocument));
            }

            more.Children.Add(Answers);
            if (p.ExpediteAvailable)
            {
                more.Children.Add(Ui.Tick(Expedite, L.T("apply.expedite")));
            }

            more.Children.Add(Ui.Tick(Priority, L.T("apply.priority")));
            more.Children.Add(target);
            Selected.CheckedChanged += (_, e) => more.IsVisible = e.Value;
            var details = new Button { Text = L.T("apply.details"), Style = Ui.Style("LinkButton"), HorizontalOptions = LayoutOptions.Start };
            details.Clicked += async (_, _) => await page.Navigation.PushAsync(new ServiceDetailPage(item));
            var name = new VerticalStackLayout { Children = { new Label { Text = Countries.Name(item.Destination), FontAttributes = FontAttributes.Bold, FontSize = 16 }, Ui.Note(item.Name) } };
            View = Ui.Card(Ui.Tick(Selected, name), Ui.Note(RichContent.Text(p.Content?.Summary, p.DefaultLanguage, p.Description)), Ui.Chips(Facts(item, open)), details, more);
        }

        public CatalogueItem Item { get; }

        public CheckBox Selected { get; } = new();

        public CheckBox Expedite { get; } = new();

        public CheckBox Priority { get; } = new();

        public ChoiceBox TravelDocument { get; }

        public AnswerFields Answers { get; }

        public Border View { get; }

        private static IEnumerable<Border> Facts(CatalogueItem item, bool open)
        {
            var p = item.Publication;
            yield return Ui.Chip(L.T("apply.validDays", ("days", p.ValidityDays)));
            yield return Ui.Chip(L.T("apply.stayDays", ("days", p.MaxStayDays)));
            yield return Ui.Chip(ServicesPage.Entries(p));
            if (p.Attachments is { Count: > 0 } documents)
            {
                yield return Ui.Chip(L.N("svc.documentsCount", documents.Count));
            }

            yield return Ui.Chip(L.T("apply.version", ("version", item.Version)));
            (bool Shown, string Text, string Tone)[] others =
            [
                (!open, "apply.inPerson.badge", "Warning"),
                (p.Benefits?.FastTrackLanes == true, "apply.fastTrack", "Success"),
                (p.Kind == "laneEnrolment", "apply.laneEnrolment", "Chip"),
                (p.NationalAuthorisation == "linked", "apply.nationallyLinked", "Chip"),
                (p.TravelDocuments?.Contains("ID") == true, "apply.idCardAccepted", "Chip"),
                (p.FirstApproval == "required", "apply.firstApprovalRequired", "Chip"),
                (p.Identity?.Employer == true, p.Identity?.EmployerRequired == true ? "apply.employerRequired" : "apply.employerShared", "Chip"),
            ];
            foreach (var (_, text, tone) in others.Where(o => o.Shown))
            {
                yield return Ui.Chip(L.T(text), tone);
            }
        }
    }
}
