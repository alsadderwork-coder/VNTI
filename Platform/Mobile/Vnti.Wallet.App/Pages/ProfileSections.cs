namespace Vnti.Wallet.App.Pages;

/// <summary>Names in other scripts, other names and former names (ADR-063): declarations of the traveller, not verified.</summary>
internal sealed class NamesSection : ContentView
{
    private static readonly string[] Scripts = ["Arab", "Latn", "Cyrl", "Grek", "Hebr", "Deva", "Thai", "Hani"];
    private static readonly string[] Purposes = ["native", "alias", "previous"];
    private readonly LivePage _page;
    private readonly List<Row> _names = [];
    private readonly VerticalStackLayout _rows = new() { Spacing = 14 };

    public NamesSection(LivePage page, IEnumerable<NameView> names)
    {
        _page = page;
        foreach (var name in names)
        {
            Add(name);
        }

        var add = new Button { Text = L.T("profile.names.add"), Style = Ui.Style("SecondaryButton") };
        add.Clicked += (_, _) =>
        {
            Add(null);
            _page.Typed = true;
        };
        Content = Ui.Card(Ui.SectionTitle(L.T("profile.names.title")), _rows, add);
    }

    /// <summary>The rows with a name in them; a row left empty is not a name.</summary>
    public IReadOnlyList<NameInput> Names =>
    [
        .. _names.Select(n => new NameInput(n.Script.Value!, n.Purpose.Value!, n.Given.Text?.Trim() ?? string.Empty, n.Surname.Text?.Trim() ?? string.Empty))
            .Where(n => n.GivenNames.Length > 0 || n.Surname.Length > 0),
    ];

    private void Add(NameView? name)
    {
        var row = new Row(
            new ChoiceBox([.. Scripts.Select(s => new Choice(s, L.T($"script.{s}")))], name?.Script ?? Scripts[0]),
            new ChoiceBox([.. Purposes.Select(p => new Choice(p, L.T($"profile.names.{p}")))], name?.Purpose ?? Purposes[0]),
            new Entry { Text = name?.GivenNames },
            new Entry { Text = name?.Surname });
        VerticalStackLayout? view = null;
        var remove = Icon.Delete(_page, L.T("profile.names.remove"), async () =>
        {
            // An empty row holds nothing to ask about.
            if ((!string.IsNullOrWhiteSpace(row.Given.Text) || !string.IsNullOrWhiteSpace(row.Surname.Text)) && !await Ui.RemovesAsync(_page, "profile.names.removeAsk"))
            {
                return;
            }

            _names.Remove(row);
            _rows.Children.Remove(view!);
            _page.Typed = true;
        });
        remove.HorizontalOptions = LayoutOptions.End;
        view = new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                remove,
                FormField.Choice(L.T("profile.names.script"), row.Script, required: false),
                FormField.Choice(L.T("profile.names.kind"), row.Purpose, required: false),
                FormField.Text(L.T("field.givenNames"), row.Given, required: false),
                FormField.Text(L.T("field.surname"), row.Surname, required: false),
            },
        };
        _names.Add(row);
        _rows.Children.Add(view);
    }

    private sealed record Row(ChoiceBox Script, ChoiceBox Purpose, Entry Given, Entry Surname);
}

/// <summary>The fields of an address and a phone number, as in the profile. For a delivery the ones a parcel needs are required.</summary>
internal sealed class AddressFields
{
    private readonly Entry _line1;
    private readonly Entry _line2;
    private readonly ChoiceBox _cities;
    private readonly Entry _city;
    private readonly IReadOnlyDictionary<string, List<City>> _lists;
    private readonly Entry _region;
    private readonly Entry _postal;
    private readonly ChoiceBox _country;
    private readonly PhoneBox _phone;

    /// <param name="typed">What was typed before and is not in the profile yet.</param>
    public AddressFields(ProfileView profile, IReadOnlyDictionary<string, List<City>> cities, bool required, ContactDetails? typed = null)
    {
        var c = typed ?? profile.Contact;
        _lists = cities;
        _line1 = new Entry { Text = c?.AddressLine1, MaxLength = 120 };
        _line2 = new Entry { Text = c?.AddressLine2, MaxLength = 120 };
        _city = new Entry { MaxLength = 80 };
        _region = new Entry { Text = c?.Region, MaxLength = 80 };
        _postal = new Entry { Text = c?.PostalCode, MaxLength = 20, FlowDirection = FlowDirection.LeftToRight };
        _country = new ChoiceBox(Countries.World(), c?.Country, optional: !required);
        _cities = new ChoiceBox([], placeholder: L.T("profile.contact.citySearch"), optional: !required);
        var closed = FormField.Text(L.T("profile.contact.city"), new Entry { Placeholder = L.T("profile.contact.countryFirst"), IsEnabled = false }, required: false);
        var listed = FormField.Choice(L.T("profile.contact.city"), _cities, required);
        var open = FormField.Text(L.T("profile.contact.city"), _city, required);
        // The city follows the country: its list, or a text field where there is none; closed until a country is chosen.
        void Follow()
        {
            closed.IsVisible = _country.Value is null;
            listed.IsVisible = Listed.Count > 0;
            open.IsVisible = _country.Value is not null && (Listed.Count == 0 || _cities.Value == ChoiceBox.Other);
        }

        Restore(c);
        _country.Changed += (_, _) =>
        {
            // Another country has other cities.
            _city.Text = string.Empty;
            Offer(null);
            Follow();
        };
        _cities.Changed += (_, _) => Follow();
        Follow();
        _phone = new PhoneBox(c?.Phone, Countries.Find(c?.Country ?? ApplicationRules.Nationality(profile))?.Alpha2 ?? AppSettings.HomeCountry);
        Phone = new FormField(L.T("profile.contact.phone"), _phone, required, () => _phone.Check() ?? (required && _phone.E164 is null ? L.T("app.rule.required") : null));
        All =
        [
            FormField.Choice(L.T("profile.contact.country"), _country, required),
            closed,
            listed,
            open,
            FormField.Text(L.T("profile.contact.line1"), _line1, required),
            FormField.Text(L.T("profile.contact.line2"), _line2, required: false),
            FormField.Text(L.T("profile.contact.region"), _region, required: false),
            FormField.Text(L.T("profile.contact.postalCode"), _postal, required: false),
            Phone,
        ];
    }

    public FormField Phone { get; }

    public FormField[] All { get; }

    public ContactDetails Value
    {
        get
        {
            var known = Listed.FirstOrDefault(c => c.Code == _cities.Value);
            var typed = Text(_city);
            // A listed city goes by its code, with its English name for whoever has no list.
            var city = known is null ? typed : known.Name.GetValueOrDefault("en") ?? known.Code;
            return new(Text(_line1), Text(_line2), city, Text(_region), Text(_postal), _country.Value, _phone.E164, known?.Code, known is null && typed is not null && Listed.Count > 0);
        }
    }

    private List<City> Listed => _country.Value is { } country ? _lists.GetValueOrDefault(country) ?? [] : [];

    private void Offer(string? value) =>
        _cities.Use(Listed.Count == 0 ? [] : [.. Listed.Select(c => new Choice(c.Code, L.Pick(c.Name, fallback: c.Code))).OrderBy(c => c.Text, StringComparer.CurrentCultureIgnoreCase), new Choice(ChoiceBox.Other, L.T("profile.contact.cityOther"))], value);

    /// <summary>An address from before the lists: its city by code, else by its name in any language, else as it was typed.</summary>
    private void Restore(ContactDetails? c)
    {
        if (Listed.Count == 0 || string.IsNullOrEmpty(c?.City))
        {
            _city.Text = c?.City;
            Offer(null);
            return;
        }

        var known = Listed.FirstOrDefault(x => x.Code == c.CityCode) ?? Listed.FirstOrDefault(x => x.Name.Values.Any(n => string.Equals(n, c.City, StringComparison.OrdinalIgnoreCase)));
        _city.Text = known is null ? c.City : null;
        Offer(known?.Code ?? ChoiceBox.Other);
    }

    private static string? Text(Entry entry) => string.IsNullOrWhiteSpace(entry.Text) ? null : entry.Text.Trim();
}

/// <summary>Address and phone (ADR-051 decision 6), sent to the home country and to a country whose service asks for them (ADR-097).</summary>
internal sealed class ContactSection : ContentView
{
    private readonly bool _had;
    private readonly AddressFields _fields;

    public ContactSection(ProfileView profile, IReadOnlyDictionary<string, List<City>> cities, bool required = false, ContactDetails? typed = null)
    {
        _had = profile.Contact is not null;
        _fields = new AddressFields(profile, cities, required, typed);
        Content = Ui.Card([Ui.SectionTitle(L.T("profile.contact.title")), .. _fields.All]);
    }

    public FormField Phone => _fields.Phone;

    public IReadOnlyList<FormField> Fields => _fields.All;

    /// <summary>The fields as typed, complete or not; null when all are empty.</summary>
    public ContactDetails? Typed => _fields.Value is var c && c == new ContactDetails(null, null, null, null, null, null, null) ? null : c;

    public bool IsComplete => Typed is { AddressLine1: not null, City: not null, Country: not null, Phone: not null };

    /// <summary>Saves what is filled in; all fields empty removes what was kept.</summary>
    public async Task SaveAsync(HomeApi api)
    {
        if (Typed is not null || _had)
        {
            await api.SaveContactAsync(Typed, CancellationToken.None);
        }
    }
}

/// <summary>A bank statement, payslip or salary certificate, with what was read from it. Changes are saved with the page.</summary>
internal sealed class FinancialSection : ContentView
{
    private const int Largest = 5 * 1024 * 1024;
    private static readonly string[] Types = ["application/pdf", "image/jpeg", "image/png"];
    private readonly HashSet<Guid> _removed = [];
    private PickedFile? _added;

    public FinancialSection(LivePage page, HomeApi api, IEnumerable<FinancialDocumentView> documents)
    {
        var chosen = Ui.Note(string.Empty);
        var choose = new Button { Text = L.T("app.file.add"), Style = Ui.Style("SecondaryButton") };
        var field = new FormField(L.T("profile.financial.upload"), new VerticalStackLayout { Spacing = 6, Children = { chosen, choose } }, required: false, () => null);
        choose.Clicked += async (_, _) => await Ui.RunAsync(page, choose, async () =>
        {
            if (await PickedFiles.AskAsync(page, L.T("profile.financial.title"), Types) is not { } file)
            {
                return;
            }

            if (!Types.Contains(file.MediaType) || file.Content.Length > Largest)
            {
                field.Fail(L.T(Types.Contains(file.MediaType) ? "profile.financial.fileSize" : "profile.financial.fileType"));
                return;
            }

            _added = file;
            chosen.Text = file.Name;
            chosen.IsVisible = true;
            field.Changed();
        });
        List<IView> children = [Ui.SectionTitle(L.T("profile.financial.title")), field];
        // A bank connection is not offered here, as on the portal; it stays with the account that made it.
        children.AddRange(documents.Where(d => d.Method != "open-banking").Select(d => Row(page, api, d)));
        Content = Ui.Card([.. children]);
    }

    public async Task SaveAsync(HomeApi api)
    {
        foreach (var id in _removed)
        {
            await api.DeleteFinancialAsync(id, CancellationToken.None);
        }

        if (_added is { } file)
        {
            await api.UploadFinancialAsync(file, CancellationToken.None);
        }
    }

    private VerticalStackLayout Row(LivePage page, HomeApi api, FinancialDocumentView d)
    {
        var facts = new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                Ui.TitleWithChip(L.Status(d.DocumentClass ?? "Unknown"), d.Issues.Count == 0 ? L.T("profile.financial.noIssues") : L.Status(d.Status), d.Issues.Count == 0 ? "Success" : "Warning"),
                Ui.Note(d.Assertions?.AverageBalance is { } average ? $"{L.T("profile.financial.average")}: {L.Money(average, d.Assertions.Currency ?? string.Empty)}" : string.Empty),
                Ui.Note(string.Join("\n", d.Issues.Select(i => i.Detail))),
            },
        };
        Icon? remove = null;
        remove = Icon.Delete(page, $"{L.T("profile.financial.delete")}: {d.FileName}", () =>
        {
            var gone = _removed.Add(d.Id);
            if (!gone)
            {
                _removed.Remove(d.Id);
            }

            facts.Opacity = gone ? 0.45 : 1;
            remove!.Undoes(gone, $"{L.T(gone ? "profile.financial.undo" : "profile.financial.delete")}: {d.FileName}");
            page.Typed = true;
            return Task.CompletedTask;
        });
        var view = Icon.View(page, L.T("ui.viewer.open", ("name", d.FileName)), async () => await ViewerPage.OpenAsync(page, d.FileName, d.MediaType!, await api.FinancialContentAsync(d.Id, CancellationToken.None)));
        view.IsVisible = d.MediaType is not null;
        return new VerticalStackLayout { Spacing = 4, Children = { Ui.FileLine(d.FileName, view, remove), facts } };
    }
}

/// <summary>Identity documents that are not the passport (ADR-033, ADR-077), added and removed at once.</summary>
internal sealed class OtherDocumentsSection : ContentView
{
    public OtherDocumentsSection(LivePage page, HomeApi api, ProfileView profile, IReadOnlyList<DocumentTypeView> types, Func<Task> reload)
    {
        var others = types.Where(t => t.Code != "P").ToList();
        var held = profile.Documents.Where(d => d is { Status: "Active", DocumentType: not "P" }).ToList();
        IsVisible = others.Count > 0 || held.Count > 0;
        List<IView> children = [Ui.SectionTitle(L.T("profile.other.title"))];
        foreach (var d in held)
        {
            var label = types.FirstOrDefault(t => t.Code == d.DocumentType)?.Label ?? d.DocumentType;
            var remove = Icon.Delete(page, $"{L.T("profile.other.remove")}: {label}", async () =>
            {
                if (await SavedAsync(page) && await Ui.RemovesAsync(page, "profile.other.removeAsk"))
                {
                    await api.RemoveDocumentAsync(d.Id, CancellationToken.None);
                    Ui.Toast(L.T("profile.other.removed"));
                    await reload();
                }
            });
            children.Add(Ui.TitleWithIcon(Ui.Fact(label, $"{d.NumberMasked} · {Countries.Name(d.IssuingCountry)} · {L.Date(d.ExpiresOn)}"), remove));
        }

        if (others.Count > 0)
        {
            var add = new Button { Text = L.T("profile.other.add"), Style = Ui.Style("SecondaryButton") };
            add.Clicked += async (_, _) => await Ui.RunAsync(page, add, async () =>
            {
                if (await SavedAsync(page) && await AddPage.AskAsync(page, api, others, ApplicationRules.Nationality(profile)))
                {
                    await reload();
                }
            });
            children.Add(add);
        }

        Content = Ui.Card([.. children]);
    }

    /// <summary>These act at once and draw the page again, so what else was typed on it is saved first.</summary>
    private static async Task<bool> SavedAsync(LivePage page)
    {
        if (page.Typed)
        {
            await page.DisplayAlertAsync(L.T("profile.other.title"), L.T("app.saveFirst"), L.T("app.ok"));
        }

        return !page.Typed;
    }

    private sealed class AddPage : ContentPage
    {
        private readonly TaskCompletionSource<bool> _saved = new();

        private AddPage(HomeApi api, IReadOnlyList<DocumentTypeView> types, string? nationality)
        {
            Title = L.T("profile.other.add");
            var type = new ChoiceBox([.. types.Select(t => new Choice(t.Code, t.Label))], types[0].Code);
            var issuer = new ChoiceBox(Countries.World(), nationality);
            var number = new Entry { IsTextPredictionEnabled = false, FlowDirection = FlowDirection.LeftToRight };
            var expiry = new DateBox(null, DateOnly.FromDateTime(DateTime.Today.AddDays(1)), DateOnly.FromDateTime(DateTime.Today.AddYears(50)));
            FormField[] fields =
            [
                FormField.Choice(L.T("profile.documents.documentType"), type),
                FormField.Choice(L.T("profile.passport.issuer"), issuer),
                FormField.Text(L.T("profile.documents.documentNumber"), number, v => FieldRules.DocumentNumber(v).Length == 0 ? L.T("app.rule.required") : null),
                FormField.Date(L.T("profile.documents.expiryDate"), expiry),
            ];
            var save = new Button { Text = L.T("profile.other.save") };
            save.Clicked += async (_, _) => await Ui.RunAsync(this, save, async () =>
            {
                if (await FormField.CheckAsync(fields))
                {
                    await api.SaveDocumentAsync(new DocumentInput(type.Value!, issuer.Value!, FieldRules.DocumentNumber(number.Text), expiry.Value!.Value), CancellationToken.None);
                    await FinishAsync(true);
                }
            });
            ToolbarItems.Add(new ToolbarItem(L.T("ui.close"), null, async () => await FinishAsync(false)));
            Content = Ui.Page([Ui.Note(L.T("profile.other.addBody")), .. fields, save]);
        }

        public static async Task<bool> AskAsync(Page from, HomeApi api, IReadOnlyList<DocumentTypeView> types, string? nationality)
        {
            var page = new AddPage(api, types, nationality);
            await Ui.OpenOverAsync(from.Navigation, page);
            return await page._saved.Task;
        }

        protected override bool OnBackButtonPressed()
        {
            _ = FinishAsync(false);
            return true;
        }

        private async Task FinishAsync(bool saved)
        {
            if (!_saved.Task.IsCompleted)
            {
                await Ui.CloseOverAsync(this);
                _saved.TrySetResult(saved);
            }
        }
    }
}
