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
        Content = Ui.Card(Ui.SectionTitle(L.T("profile.names.title")), Ui.Note(L.T("profile.names.lead")), _rows, add);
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
        var remove = new Button { Text = L.T("profile.names.remove"), Style = Ui.Style("DangerButton"), HorizontalOptions = LayoutOptions.Start };
        var view = new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                FormField.Choice(L.T("profile.names.script"), row.Script, required: false),
                FormField.Choice(L.T("profile.names.kind"), row.Purpose, required: false),
                FormField.Text(L.T("field.givenNames"), row.Given, required: false),
                FormField.Text(L.T("field.surname"), row.Surname, required: false),
                remove,
            },
        };
        remove.Clicked += (_, _) =>
        {
            _names.Remove(row);
            _rows.Children.Remove(view);
            _page.Typed = true;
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
    private readonly Entry _city;
    private readonly Entry _region;
    private readonly Entry _postal;
    private readonly ChoiceBox _country;
    private readonly PhoneBox _phone;

    /// <param name="typed">What was typed before and is not in the profile yet.</param>
    public AddressFields(ProfileView profile, bool required, ContactDetails? typed = null)
    {
        var c = typed ?? profile.Contact;
        _line1 = new Entry { Text = c?.AddressLine1, MaxLength = 120 };
        _line2 = new Entry { Text = c?.AddressLine2, MaxLength = 120 };
        _city = new Entry { Text = c?.City, MaxLength = 80 };
        _region = new Entry { Text = c?.Region, MaxLength = 80 };
        _postal = new Entry { Text = c?.PostalCode, MaxLength = 20, FlowDirection = FlowDirection.LeftToRight };
        _country = new ChoiceBox(Countries.World(), c?.Country, optional: !required);
        _phone = new PhoneBox(c?.Phone, Countries.Find(c?.Country ?? ApplicationRules.Nationality(profile))?.Alpha2 ?? AppSettings.HomeCountry);
        Phone = new FormField(L.T("profile.contact.phone"), _phone, required, () => _phone.Check() ?? (required && _phone.E164 is null ? L.T("app.rule.required") : null));
        All =
        [
            FormField.Text(L.T("profile.contact.line1"), _line1, required),
            FormField.Text(L.T("profile.contact.line2"), _line2, required: false),
            FormField.Text(L.T("profile.contact.city"), _city, required),
            FormField.Text(L.T("profile.contact.region"), _region, required: false),
            FormField.Text(L.T("profile.contact.postalCode"), _postal, required: false),
            FormField.Choice(L.T("profile.contact.country"), _country, required),
            Phone,
        ];
    }

    public FormField Phone { get; }

    public FormField[] All { get; }

    public ContactDetails Value => new(Text(_line1), Text(_line2), Text(_city), Text(_region), Text(_postal), _country.Value, _phone.E164);

    private static string? Text(Entry entry) => string.IsNullOrWhiteSpace(entry.Text) ? null : entry.Text.Trim();
}

/// <summary>Address and phone (ADR-051 decision 6), sent to the home country and to a country whose service asks for them (ADR-097).</summary>
internal sealed class ContactSection : ContentView
{
    private readonly bool _had;
    private readonly AddressFields _fields;

    public ContactSection(ProfileView profile, string lead, bool required = false, ContactDetails? typed = null)
    {
        _had = profile.Contact is not null;
        _fields = new AddressFields(profile, required, typed);
        Content = Ui.Card([Ui.SectionTitle(L.T("profile.contact.title")), Ui.Note(lead), .. _fields.All]);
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
        List<IView> children = [Ui.SectionTitle(L.T("profile.financial.title")), Ui.Note(L.T("profile.financial.lead")), field];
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
        List<IView> children = [Ui.SectionTitle(L.T("profile.other.title")), Ui.Note(L.T("profile.other.lead"))];
        foreach (var d in held)
        {
            var remove = new Button { Text = L.T("profile.other.remove"), Style = Ui.Style("DangerButton"), HorizontalOptions = LayoutOptions.Start };
            remove.Clicked += async (_, _) => await Ui.RunAsync(page, remove, async () =>
            {
                if (await SavedAsync(page) && await page.DisplayAlertAsync(L.T("profile.other.remove"), L.T("profile.other.removeBody"), L.T("profile.other.remove"), L.T("ui.cancel")))
                {
                    await api.RemoveDocumentAsync(d.Id, CancellationToken.None);
                    Ui.Toast(L.T("profile.other.removed"));
                    await reload();
                }
            });
            children.Add(Ui.Fact(types.FirstOrDefault(t => t.Code == d.DocumentType)?.Label ?? d.DocumentType, $"{d.NumberMasked} · {Countries.Name(d.IssuingCountry)} · {L.Date(d.ExpiresOn)}"));
            children.Add(remove);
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
