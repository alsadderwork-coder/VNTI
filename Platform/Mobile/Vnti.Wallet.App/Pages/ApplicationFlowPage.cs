namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The one guided application, the same five steps as the portal (ADR-063, ADR-079): details and passport, countries, only
/// what those countries ask for, the identity check, then review, consent and submit. Each step saves what it collects; a
/// later step opens once the earlier ones are complete, and going back loses nothing.
/// </summary>
public sealed class ApplicationFlowPage : LivePage
{
    private static readonly string[] Steps = ["details", "countries", "requirements", "identity", "review"];

    private readonly HomeApi _api;
    private readonly IPassportChipReader _reader;
    private readonly IIdentityCapture _capture;
    private readonly IMrzScanner _scanner;
    private readonly VerticalStackLayout _body = new() { Spacing = 14 };
    private string? _asked;
    private ProfileView? _answer;
    private bool _started;

    /// <summary>Keeps what the current step shows before another one opens; false when the step must stay open.</summary>
    private Func<Task<bool>> _keep = static () => Task.FromResult(true);

    public ApplicationFlowPage(HomeApi api, IPassportChipReader reader, IIdentityCapture capture, IMrzScanner scanner)
    {
        _api = api;
        _reader = reader;
        _capture = capture;
        _scanner = scanner;
        Title = L.T("nav.application");
        Content = Ui.Page(_body);
    }

    protected override async Task LoadAsync()
    {
        var ct = CancellationToken.None;
        var submissions = await _api.SubmissionsAsync(ct);
        if (submissions.Any(s => s.Open && !s.IsDraft))
        {
            // ADR-051 decision 2: one application at a time; the menu now shows it. An unpaid one is a draft, which the new one replaces (ADR-083).
            await App.Root.EnterAsync();
            return;
        }

        var profile = _api.ProfileAsync(ct);
        var catalogue = _api.CatalogueAsync(ct);
        var countries = _api.CountryProfilesAsync(ct);
        var first = _api.FirstApprovalAsync(ct);
        var uploads = _api.AttachmentsAsync(ct);
        var employer = _api.EmployerAsync(ct);
        await Task.WhenAll(profile, catalogue, countries, first, uploads, employer);
        MemberDirectory.Take(await countries);
        var draft = await FlowDraft.ReadAsync();
        if (!_started && (await profile).IdentityCheckDue && draft.Countries.Count == 0)
        {
            // ADR-086: a new application after an earlier one starts at its first step, with what is known filled in.
            _asked = "details";
        }

        _started = true;
        Show(new Data(await profile, ApplicationRules.Offered(await catalogue, await countries, await first), ApplicationRules.WithheldBy(await countries, AppSettings.HomeCountry),
            await first, await uploads, await employer, draft, submissions.Any(s => s.IsDraft)));
    }

    private void Show(Data data)
    {
        var done = data.Done();
        var firstOpen = Array.FindIndex(Steps, s => !done.Contains(s));
        var asked = Array.IndexOf(Steps, _asked);
        var step = asked >= 0 && asked <= firstOpen ? asked : firstOpen;
        _asked = Steps[step];
        _keep = static () => Task.FromResult(true);
        _body.Children.Clear();
        _body.Children.Add(Ui.Hero(L.T("flow.title"), null, L.T("flow.lead")));
        _body.Children.Add(StepBar(done, step, firstOpen));
        IEnumerable<IView> views = Steps[step] switch
        {
            "details" => Details(data),
            "countries" => ChooseCountries(data),
            "requirements" => Requirements(data),
            "identity" => Identity(data, done.Contains("identity")),
            _ => Review(data),
        };
        foreach (var view in views)
        {
            _body.Children.Add(view);
        }
    }

    private async Task GoAsync(string? step)
    {
        _asked = step;
        await LoadAgainAsync();
        await Ui.ToTopAsync(_body);
    }

    /// <summary>Back, or a step above: keeps what was typed, then opens that step.</summary>
    private async Task LeaveToAsync(string step)
    {
        if (await _keep())
        {
            await GoAsync(step);
        }
    }

    private Border StepBar(IReadOnlySet<string> done, int current, int reachable)
    {
        var rows = new VerticalStackLayout { Spacing = 2 };
        for (var i = 0; i < Steps.Length; i++)
        {
            var step = Steps[i];
            var open = i <= reachable && i != current;
            var name = L.T($"flow.step.{step}");
            var label = new Label { Text = name, FontSize = 15, VerticalOptions = LayoutOptions.Center, FontAttributes = i == current ? FontAttributes.Bold : FontAttributes.None }
                .Themed(Label.TextColorProperty, i <= reachable ? "OnSurface" : "Muted");
            var mark = Ui.Chip(done.Contains(step) ? "✓" : $"{i + 1}", done.Contains(step) ? "Success" : i == current ? "Warning" : "Chip");
            mark.Margin = 0;
            mark.MinimumWidthRequest = 34;
            var row = new Grid { ColumnDefinitions = [new ColumnDefinition(new GridLength(44)), new ColumnDefinition(GridLength.Star)], MinimumHeightRequest = 44 };
            mark.VerticalOptions = LayoutOptions.Center;
            row.Add(mark, 0, 0);
            row.Add(label, 1, 0);
            SemanticProperties.SetDescription(row, $"{L.T("flow.stepN", ("n", i + 1))}: {name}");
            if (open)
            {
                row.Tapped(() => Ui.RunAsync(this, null, () => LeaveToAsync(step)));
            }

            rows.Children.Add(row);
        }

        return Ui.Card(rows);
    }

    private IEnumerable<IView> Details(Data data)
    {
        var personal = new PersonalSection(data.Profile);
        var passport = new PassportSection(this, _api, _reader, _scanner, data.Profile, personal, () => GoAsync("details"));
        var save = new Button { Text = L.T("profile.saveDetails") };
        async Task<bool> KeepAsync()
        {
            if (!await FormField.CheckAsync([.. passport.Fields, .. personal.Fields]))
            {
                return false;
            }

            await personal.SaveAsync(_api);
            return await passport.SaveAsync();
        }

        _keep = KeepAsync;
        save.Clicked += async (_, _) => await Ui.RunAsync(this, save, async () =>
        {
            if (await KeepAsync())
            {
                await GoAsync(null);
            }
        });
        return [passport, personal, save];
    }

    private IEnumerable<IView> ChooseCountries(Data data)
    {
        var needsCheck = data.First.NeedsInPersonCheck?.ToHashSet() ?? [];
        var continues = new Button { Text = L.T("flow.continue") };
        var boxes = new Dictionary<string, CheckBox>();
        // ADR-074: every member that accepts the traveller is ticked at first; the traveller may untick any.
        var ticked = data.Draft.Countries.Count > 0 ? data.Draft.Countries : [.. data.Offered.Select(i => i.Destination)];
        IReadOnlyList<string> Picked() => [.. boxes.Where(b => b.Value.IsChecked).Select(b => b.Key)];
        List<IView> rows =
        [
            Ui.SectionTitle(L.T("flow.countries.title")),
            Ui.Note(data.First.Kind switch
            {
                "home" => L.T("apply.first.home", ("country", Countries.Name(data.First.Country))),
                "primary" => L.T("apply.first.host", ("country", Countries.Name(data.First.Country))),
                _ => L.T("flow.countries.lead"),
            }),
        ];
        foreach (var item in data.Offered)
        {
            var open = !needsCheck.Contains(item.Destination);
            var box = new CheckBox { IsEnabled = open, IsChecked = open && ticked.Contains(item.Destination) };
            box.CheckedChanged += (_, _) => continues.IsEnabled = boxes.Values.Any(b => b.IsChecked);
            boxes[item.Destination] = box;
            var words = new VerticalStackLayout
            {
                Spacing = 1,
                Children =
                {
                    new Label { Text = Countries.Name(item.Destination), FontSize = 16, FontAttributes = FontAttributes.Bold },
                    Ui.Note($"{item.Name} · {L.T("apply.validDays", ("days", item.Publication.ValidityDays))}"),
                },
            };
            if (!open)
            {
                words.Children.Add(Ui.Chip(L.T("apply.inPerson.badge"), "Warning"));
            }

            SemanticProperties.SetDescription(box, Countries.Name(item.Destination));
            rows.Add(Ui.Tick(box, words));
        }

        if (data.Offered.Count == 0)
        {
            rows.Add(Ui.Notice(null, L.T("apply.noProducts")));
        }

        async Task<bool> KeepAsync()
        {
            await (data.Draft with { Countries = Picked() }).SaveAsync();
            return true;
        }

        _keep = KeepAsync;
        continues.IsEnabled = boxes.Values.Any(b => b.IsChecked);
        continues.Clicked += async (_, _) => await Ui.RunAsync(this, continues, async () =>
        {
            await KeepAsync();
            await GoAsync("requirements");
        });
        return [Ui.Card([.. rows]), Buttons("details", continues)];
    }

    private IEnumerable<IView> Requirements(Data data)
    {
        var documents = new DocumentsSection(this, _api, data.Documents(), data.Uploads, L.T("flow.docs.title"), L.T("flow.docs.lead"), L.T("flow.docs.none"));
        List<IView> views = [documents];
        EmployerSection? employer = null;
        if (data.EmployerAsked)
        {
            // What was typed before going back, when it was not complete enough for the profile.
            employer = new EmployerSection(data.Draft.Employer ?? data.Employer, data.Employer is not null, Lead("flow.employer.home", "flow.employer.lead"), data.EmployerRequired);
            views.Add(employer);
        }

        ContactSection? contact = null;
        if (data.ContactAsked)
        {
            contact = new ContactSection(data.Profile, Lead("flow.contact.home", "flow.contact.lead"), data.ContactRequired, data.Draft.Contact);
            views.Add(contact);
        }

        string Lead(string home, string other) => data.HomeApproves ? L.T(home, ("country", Countries.Name(data.First.Country))) : L.T(other);

        var asked = new Dictionary<string, AnswerFields>();
        foreach (var item in data.Chosen.Where(i => ApplicationRules.HasQuestions(i.Publication, data.Nationality)))
        {
            var key = FlowDraft.KeyOf(item);
            var fields = asked[key] = AnswerFields.Of(item.Publication, data.Nationality, data.Draft.Answers.GetValueOrDefault(key));
            views.Add(Ui.Card(Ui.SectionTitle(Countries.Name(item.Destination)), Ui.Note(L.T("flow.questions.lead")), fields));
        }

        var missing = new ContentView();
        void ShowMissing() => missing.Content = documents.Missing is { Count: > 0 } names ? Ui.Notice(L.T("apply.docs.missing"), string.Join("\n", names), "Danger") : null;
        documents.Changed += (_, _) => ShowMissing();
        ShowMissing();
        views.Add(missing);

        async Task<bool> KeepAsync()
        {
            EmployerDetails? unfinished = null;
            if (employer is { Typed: null } or { IsComplete: true })
            {
                await employer.SaveAsync(_api);
            }
            else
            {
                unfinished = employer?.Typed;
            }

            ContactDetails? unfinishedContact = null;
            if (contact is { Typed: null } or { IsComplete: true })
            {
                await contact.SaveAsync(_api);
            }
            else
            {
                unfinishedContact = contact?.Typed;
            }

            await (data.Draft.With(asked.Select(a => KeyValuePair.Create(a.Key, a.Value.Answers))) with { Employer = unfinished, Contact = unfinishedContact }).SaveAsync();
            return true;
        }

        _keep = KeepAsync;
        var continues = new Button { Text = L.T("flow.continue") };
        continues.Clicked += async (_, _) => await Ui.RunAsync(this, continues, async () =>
        {
            if (!await FormField.CheckAsync([.. employer?.Fields ?? [], .. contact?.Fields ?? [], .. asked.Values.SelectMany(a => a.Fields)]))
            {
                return;
            }

            await KeepAsync();
            if (documents.Missing.Count > 0)
            {
                await DisplayAlertAsync(L.T("apply.docs.missing"), string.Join("\n", documents.Missing), L.T("app.ok"));
                Typed = false;
                return;
            }

            await GoAsync("identity");
        });
        views.Add(Buttons("countries", continues));
        return views;
    }

    private IEnumerable<IView> Identity(Data data, bool verified)
    {
        List<IView> rows = [Ui.SectionTitle(L.T("flow.identity.title"))];
        Button? continues = null;
        if (verified)
        {
            rows.AddRange(IdentitySection.News(data.Profile, _answer));
            rows.Add(Ui.Notice(L.T("flow.identity.done"), L.T("flow.identity.doneBody"), "Success"));
            if (ApplicationRules.CanCheckIdentity(data.Profile))
            {
                // ADR-086: not asked twice in one application, but the traveller may repeat it.
                rows.Add(Ui.Opening(L.T("profile.identity.again"), new IdentitySection(this, _api, _reader, _capture, data.Profile, CheckedAsync)));
            }

            continues = new Button { Text = L.T("flow.continue") };
            continues.Clicked += async (_, _) => await Ui.RunAsync(this, continues, () => GoAsync("review"));
        }
        else
        {
            rows.Add(Ui.Note(L.T("app.identity.lead")));
            rows.AddRange(IdentitySection.News(data.Profile, _answer));
            if (ApplicationRules.CanCheckIdentity(data.Profile))
            {
                rows.Add(new IdentitySection(this, _api, _reader, _capture, data.Profile, CheckedAsync));
            }
        }

        return [Ui.Card([.. rows]), Buttons("requirements", continues)];
    }

    /// <summary>Ahmad, 25 December 2026: a passed check goes straight on to consent and payment; else what did not pass shows, once.</summary>
    private async Task CheckedAsync(ProfileView profile)
    {
        _answer = profile;
        try
        {
            await GoAsync(ApplicationRules.CheckPassed(profile) ? "review" : "identity");
        }
        finally
        {
            _answer = null;
        }
    }

    private IEnumerable<IView> Review(Data data)
    {
        var person = data.Profile.Personal!;
        List<IView> rows =
        [
            Ui.SectionTitle(L.T("flow.review.title")),
            Ui.Note(L.T("flow.review.lead")),
            Ui.Fact(person.Name, $"{L.Date(person.DateOfBirth)} · {Countries.Name(data.Nationality)}"),
            .. data.Chosen.Select(i => Ui.Row(Countries.Name(i.Destination), i.Name)),
        ];
        AnswerFields? home = null;
        if (data.First is { Kind: "home", Publication: { Questions.Count: > 0 } approval })
        {
            home = AnswerFields.Of(approval with { Forms = null }, data.Nationality, data.Draft.Answers.GetValueOrDefault(FlowDraft.Home));
            rows.Add(home);
        }

        rows.AddRange(ApplicationRules.Withheld(data.Chosen, data.Withheld).Select(w => Ui.Notice(null,
            L.T(w.Requirement.Required ? "flow.withheld.required" : "flow.withheld.optional", ("country", Countries.Name(w.Destination)), ("document", RichContent.Text(w.Requirement.Label, w.DefaultLanguage, w.Requirement.Code))),
            w.Requirement.Required ? "Danger" : "Chip")));
        if (data.Chosen.Where(i => i.Publication.TakesFinancialFiles).Select(i => Countries.Name(i.Destination)).ToList() is { Count: > 0 } financial)
        {
            rows.Add(Ui.Note(L.T("flow.financialFiles", ("countries", L.Join(financial)))));
        }

        // The country that holds the profile of a citizen of a non-member decides first, so it must be chosen.
        var hostMissing = data.First is { Kind: "primary", Country: { } host } && data.Chosen.All(i => i.Destination != host);
        if (hostMissing)
        {
            rows.Add(Ui.Notice(null, L.T("apply.first.hostMissing", ("country", Countries.Name(data.First.Country))), "Danger"));
        }

        if (data.First.Kind != "none")
        {
            rows.Add(Ui.Note(L.T("apply.first.payEach", ("country", Countries.Name(data.First.Country)))));
        }

        if (data.First.Publication is { Fees.Count: > 0 } || data.Chosen.Any(i => i.Publication.Fees.Count > 0))
        {
            rows.Add(new Label { Text = L.T("apply.noRefund"), FontAttributes = FontAttributes.Bold, FontSize = 14 });
        }

        rows.Add(Ui.Note(L.T("apply.first.card")));
        if (data.Replaces)
        {
            rows.Add(Ui.Notice(null, L.T("applications.draft.replaces"), "Warning"));
        }

        var consent = Consent();
        rows.Add(consent);

        async Task<bool> KeepAsync()
        {
            if (home is not null)
            {
                await data.Draft.With([KeyValuePair.Create(FlowDraft.Home, home.Answers)]).SaveAsync();
            }

            return true;
        }

        _keep = KeepAsync;
        var submit = new Button { Text = L.T(data.First.Publication is { Fees.Count: > 0 } ? "flow.submitPay" : "flow.submit"), IsEnabled = !hostMissing };
        submit.Clicked += async (_, _) => await Ui.RunAsync(this, submit, async () =>
        {
            // Kept first, so a refusal does not empty them.
            await KeepAsync();
            if (await FormField.CheckAsync([.. home?.Fields ?? [], consent]))
            {
                await SubmitAsync(data, home?.Answers);
            }
        });
        return [Ui.Card([.. rows]), Buttons("identity", submit)];
    }

    /// <summary>The traveller's consent, without which nothing is sent.</summary>
    internal static FormField Consent()
    {
        var box = new CheckBox();
        return new FormField(null, Ui.Tick(box, FormField.Caption(L.T("apply.consent"), required: true)), required: true, () => box.IsChecked ? null : L.T("apply.consentRequired"));
    }

    private async Task SubmitAsync(Data data, IReadOnlyDictionary<string, string>? homeAnswers)
    {
        var items = data.Chosen.Select(i => new SubmissionItem(i.Destination, i.ProductCode, Expedited: false, data.Draft.Answers.GetValueOrDefault(FlowDraft.KeyOf(i)) ?? [], TravelDocument: "P")).ToList();
        try
        {
            await _api.SubmitAsync(await SealedItems.OfAsync(_api, items), homeAnswers, CancellationToken.None);
        }
        catch (HomeException e) when (e.Code == "application-open")
        {
            // Sent before, when the answer got lost on the way: go on to its payment.
        }

        FlowDraft.Forget();
        Typed = false;
        _asked = null;
        Payments.JustSent = true;
        ApplicationsPage.OpenCurrent = true;
        if (await Payments.CheckoutOfApplicationAsync(_api) is { } checkout)
        {
            Payments.JustSent = false;
            await Payments.PayAsync(this, _api, checkout);
        }

        // The menu now has the application, trips, the card and the profile.
        await App.Root.EnterAsync();
    }

    private Grid Buttons(string back, Button? next)
    {
        var previous = new Button { Text = L.T("flow.back"), Style = Ui.Style("SecondaryButton") };
        previous.Clicked += async (_, _) => await Ui.RunAsync(this, previous, () => LeaveToAsync(back));
        var grid = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)], ColumnSpacing = 12 };
        grid.Add(previous, 0, 0);
        if (next is not null)
        {
            grid.Add(next, 1, 0);
        }

        return grid;
    }

    /// <summary>What the steps show and decide on, read together.</summary>
    private sealed record Data(ProfileView Profile, IReadOnlyList<CatalogueItem> Offered, IReadOnlySet<string> Withheld, FirstApprovalPreview First, IReadOnlyList<AttachmentView> Uploads, EmployerDetails? Employer, FlowDraft Draft, bool Replaces)
    {
        public IReadOnlyList<CatalogueItem> Chosen { get; } = [.. Offered.Where(i => Draft.Countries.Contains(i.Destination))];

        public string? Nationality => ApplicationRules.Nationality(Profile);

        /// <summary>The home country always receives the employment, the address and the phone of its own citizen (ADR-097); another country only when it asks.</summary>
        public bool HomeApproves => First.Kind == "home";

        public bool EmployerAsked => HomeApproves || Chosen.Any(i => i.Publication.Identity?.Employer == true);

        public bool EmployerRequired => HomeApproves || Chosen.Any(i => i.Publication.Identity?.EmployerRequired == true);

        public bool ContactAsked => HomeApproves || Chosen.Any(i => i.Publication.Identity?.Address == true);

        public bool ContactRequired => HomeApproves || Chosen.Any(i => i.Publication.Identity?.AddressRequired == true);

        /// <summary>Only what the home country's approval and the chosen countries ask for.</summary>
        public IReadOnlyList<DocumentNeed> Documents()
        {
            List<CatalogueItem> asking = [.. ApplicationRules.HomeAsking(First), .. Chosen];
            return ApplicationRules.Documents(asking, asking.Select(i => i.Destination).ToHashSet(), Withheld);
        }

        public IReadOnlySet<string> Done()
        {
            HashSet<string> done = [];
            if (Profile.Personal is not null && ApplicationRules.PassportReady(Profile))
            {
                done.Add("details");
            }

            if (Chosen.Count > 0)
            {
                done.Add("countries");
                var held = Uploads.Where(u => u.Destination == "*").Select(u => u.RequirementCode).ToHashSet();
                if (Documents().All(d => !d.Required || held.Contains(d.Code))
                    && (!EmployerRequired || (Employer is not null && Draft.Employer is null))
                    && (!ContactRequired || (Profile.Contact is not null && Draft.Contact is null))
                    && Chosen.All(i => ApplicationRules.Answered(i.Publication, Nationality, Draft.Answers.GetValueOrDefault(FlowDraft.KeyOf(i)))))
                {
                    done.Add("requirements");
                }
            }

            if (ApplicationRules.IdentityReady(Profile))
            {
                done.Add("identity");
            }

            return done;
        }
    }
}
