using System.Globalization;
using Vnti.Wallet.App.Services;
using Vnti.Wallet.Core.Forms;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The services destinations publish, and applying to them: one submission, one independent application per chosen
/// destination (ADR-021). Each service opens its own page with the destination's content (ADR-040); the documents a
/// destination asks for are uploaded here, for that destination only, and sent only with that application.
/// </summary>
public sealed class ApplyPage : ContentPage
{
    private readonly HomeApi _home;
    private readonly VerticalStackLayout _products = new() { Spacing = 12 };
    private readonly List<Row> _rows = [];
    private readonly List<FormField> _homeDocuments = [];
    private readonly FormField _countries;
    private List<AttachmentView> _uploads = [];

    /// <summary>The home country's own approval, when it asks for documents; its files are kept in the profile ('*').</summary>
    private CatalogueItem? _homeAsking;
    private readonly Label _mode = Ui.Note(string.Empty);
    // ADR-051 decision 3: while the traveller's one application is open, this page adds countries to it.
    private SubmissionView? _open;

    public ApplyPage(HomeApi home)
    {
        _home = home;
        Title = "Apply";
        var consent = new CheckBox();
        var submit = new Button { Text = "Submit applications" };
        _countries = new FormField("Countries", Ui.Note("Select at least one country."), required: true, () => _rows.Any(r => r.Selected.IsChecked) ? null : "Select at least one country.");
        var text = FormField.Caption("I consent to sending my verified profile, answers, documents and face photos (the photo from my passport and the photo taken in my identity check) to the destinations I selected. When I ask for clearance for a trip, the photo taken for it also goes to that destination. Fingerprints, iris data and biometric templates are not sent. The service of the country where I registered sends them for me and can see which destinations I apply to, what I send, and the status (not the reasons) of my trip clearances.", required: true);
        text.FontSize = 13;
        text.WidthRequest = 280;
        var consentField = new FormField(null, new HorizontalStackLayout { Spacing = 8, Children = { consent, text } }, required: true,
            () => consent.IsChecked ? null : "Each country receives your profile, answers and documents only with your consent.");
        submit.Clicked += async (_, _) => await Ui.RunAsync(this, submit, () => SubmitAsync(consentField));

        // ADR-028: choosing every destination is one tap; nothing is sent until the traveller submits with consent.
        var selectAll = new Button { Text = "Select all destinations", Style = Ui.Style("LinkButton") };
        selectAll.Clicked += (_, _) =>
        {
            foreach (var row in _rows)
            {
                row.Selected.IsChecked = true;
            }
        };

        Content = Ui.Page(
            Ui.Hero("Where are you going?", "VNTI pre-clearance", "Choose the member countries. Each decides independently under its own law; a grant from one is not a grant from another."),
            _mode,
            _countries,
            selectAll,
            _products,
            Ui.Card(consentField),
            submit);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_rows.Count == 0)
        {
            await Ui.LoadAsync(this, LoadAsync);
            await Ui.EnterAsync(_products);
        }
    }

    private async Task SubmitAsync(FormField consent)
    {
        var chosen = _rows.Where(r => r.Selected.IsChecked).ToList();
        // ADR-040: the home refuses a submission without the required documents; every gap is shown under its field first.
        if (!await FormField.CheckAsync([_countries, .. _homeDocuments, .. chosen.SelectMany(r => r.Fields), consent]))
        {
            return;
        }

        // ADR-049: a traveller whose own country does not approve first names the country that decides first; the
        // others receive the application only after it approves.
        var first = await _home.FirstApprovalAsync(CancellationToken.None);
        string? primary = null;
        if (_open is null && first.Kind == "primary" && chosen.Count > 1)
        {
            primary = await DisplayActionSheetAsync("Which country decides first?", "Cancel", null, chosen.Select(r => r.Item.Destination).Distinct().ToArray());
            if (primary is null or "Cancel")
            {
                return;
            }
        }

        var items = chosen.Select(r => new SubmissionItem(
            r.Item.Destination,
            r.Item.ProductCode,
            r.Expedite.IsToggled,
            r.Answers.ToDictionary(a => a.Key, a => a.Value()),
            r.Priority.IsToggled,
            Primary: r.Item.Destination == primary)).ToList();

        // ADR-037: where the home country seals answers, the app seals them here, so they leave the phone readable
        // only by the destination. Each key is checked against the country roots built into the app (O13).
        var keys = await _home.AnswerKeysAsync(CancellationToken.None);
        if (keys.SealedAnswers)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (keys.Keys.FirstOrDefault(k => k.Country == items[i].Destination) is { } key)
                {
                    items[i] = items[i] with { Answers = [], SealedAnswers = Vnti.Contracts.Credentials.SealedAnswers.Seal(items[i].ProductCode, items[i].Answers, await PinnedRoots.VerifyAsync(key)) };
                }
            }
        }

        if (_open is { } open)
        {
            await _home.AddCountriesAsync(open.Id, items, CancellationToken.None);
            await DisplayAlertAsync("Countries added", $"Only the countries you added decide; what other countries already decided stays as it is. {(open.Applications.Any(a => a.Role == "HomeApproval" && a.Status != "Granted") ? $"They receive it after {Countries.Name(open.FirstApprover)} approves. " : string.Empty)}Pay the fees from Applications.", "OK");
            _uploads = [];
            _rows.Clear();
            _products.Children.Clear();
            await Shell.Current.GoToAsync("//applications-tab/applications");
            return;
        }

        await _home.SubmitAsync(items, CancellationToken.None);
        var next = first.Kind switch
        {
            "home" => $"{Countries.Name(first.Country ?? "")} approves first; the other countries receive your application after it approves.",
            "primary" when primary is not null => $"{Countries.Name(primary)} decides first; the other countries receive your application after it approves.",
            _ => "Each destination now handles its own application.",
        };
        await DisplayAlertAsync("Submitted", $"{next} Pay the fees from Applications.", "OK");
        _uploads = [];
        _rows.Clear();
        _products.Children.Clear();
        await Shell.Current.GoToAsync("//applications-tab/applications");
    }

    private async Task LoadAsync()
    {
        // After a failure in the middle, Try again starts from an empty list.
        _products.Children.Clear();
        _rows.Clear();
        var catalogue = await _home.CatalogueAsync(CancellationToken.None);
        _uploads = await _home.AttachmentsAsync(CancellationToken.None);
        _open = (await _home.SubmissionsAsync(CancellationToken.None)).FirstOrDefault(x => x.Open);
        string[] settled = ["Refused", "NotAccepted", "NotForwarded", "Withdrawn", "Revoked"];
        var included = _open?.Applications.Where(a => a.Role != "HomeApproval" && !settled.Contains(a.Status)).Select(a => a.Destination).ToHashSet() ?? [];
        catalogue = catalogue.Where(c => !included.Contains(c.Destination)).ToList();
        _mode.Text = _open is null
            ? string.Empty
            : $"Countries you choose are added to your application with {Countries.Name(_open.FirstApprover)}; only they decide.{(included.Count > 0 ? $" Already in it: {string.Join(", ", included.Select(Countries.Name))}." : string.Empty)}";
        _mode.IsVisible = _open is not null;
        if (catalogue.Count == 0)
        {
            _products.Children.Add(Ui.Empty(_open is null ? "No destination publishes a service yet." : "Every country is already in your application."));
            return;
        }

        // The home country's approval may ask for documents of its own; a country added later goes under that approval.
        _homeAsking = null;
        _homeDocuments.Clear();
        if (_open is null && await _home.FirstApprovalAsync(CancellationToken.None) is { Kind: "home", Country: { } own, Publication: { Attachments.Count: > 0 } publication } first)
        {
            _homeAsking = new CatalogueItem("*", "*", 0, first.ProductName ?? Countries.Name(own), publication);
            var rows = new VerticalStackLayout { Spacing = 8 };
            rows.Children.Add(new Label { Text = $"{Countries.Name(own)}: {_homeAsking.Name}", FontAttributes = FontAttributes.Bold, FontSize = 16 });
            foreach (var requirement in publication.Attachments!)
            {
                var document = DocumentField(_homeAsking, requirement);
                _homeDocuments.Add(document);
                rows.Children.Add(document);
            }

            _products.Children.Add(Ui.Card(rows));
        }

        // ADR-053: one service per member country, so the traveller chooses countries; should a country publish more
        // than one, its first authorisation product stands for it.
        foreach (var item in catalogue.GroupBy(c => c.Destination).Select(g => g.FirstOrDefault(c => c.Publication.Kind != "laneEnrolment") ?? g.First()))
        {
            _products.Children.Add(Build(item));
        }
    }

    private View Build(CatalogueItem item)
    {
        var p = item.Publication;
        var selected = new CheckBox();
        var expedite = new Switch { IsVisible = p.ExpediteAvailable };
        var priority = new Switch();
        var lang = p.DefaultLanguage;
        var answers = new Dictionary<string, Func<string>>();
        var details = new VerticalStackLayout { Spacing = 8, IsVisible = false };
        var fields = new List<FormField>();
        foreach (var q in p.Questions)
        {
            var label = RichContent.Text(q.Labels, lang, q.Label);
            var hint = RichContent.Text(q.Hint, lang);
            if (q.Kind == "choice")
            {
                // ADR-042: the traveller picks a label in their language; the answer is the option's code.
                var options = p.Lookups?.GetValueOrDefault(q.Lookup ?? string.Empty) ?? [];
                var picker = new Picker { Title = "Select" };
                foreach (var option in options)
                {
                    picker.Items.Add(RichContent.Text(option.Label, lang, option.Code));
                }

                answers[q.Id] = () => picker.SelectedIndex >= 0 ? options[picker.SelectedIndex].Code : string.Empty;
                fields.Add(FormField.Choice(label, picker, "Select an answer.", q.Required, hint));
            }
            else
            {
                var entry = Ui.Field(q.Kind == "date" ? "yyyy-mm-dd" : string.Empty, keyboard: q.Kind == "number" ? Keyboard.Numeric : Keyboard.Default);
                answers[q.Id] = () => entry.Text?.Trim() ?? string.Empty;
                fields.Add(FormField.Text(label, entry, v => (q.Required ? FieldRules.Required(v, "Answer this question.") : null) ?? (q.Kind == "date" ? FieldRules.Date(v) : null), q.Required, hint));
            }
        }

        foreach (var requirement in p.Attachments ?? [])
        {
            fields.Add(DocumentField(item, requirement));
        }

        foreach (var field in fields)
        {
            details.Children.Add(field);
        }

        if (p.ExpediteAvailable)
        {
            details.Children.Add(new HorizontalStackLayout { Spacing = 8, Children = { expedite, new Label { Text = "Expedited processing (extra fee)", VerticalOptions = LayoutOptions.Center } } });
        }

        details.Children.Add(new HorizontalStackLayout { Spacing = 8, Children = { priority, new Label { Text = "Handle this destination first among my applications", VerticalOptions = LayoutOptions.Center } } });
        selected.CheckedChanged += (_, e) =>
        {
            details.IsVisible = e.Value;
            _countries.Changed();
        };

        var facts = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
        foreach (var fact in ServiceDetailPage.Facts(p))
        {
            facts.Children.Add(Ui.Chip(fact));
        }

        var standard = p.Fees.Where(f => f.AppliesWhen == "always").Sum(f => f.Amount) + (p.PlatformFee?.Amount ?? 0);
        var more = new Button { Text = "Details, fees and documents", Style = Ui.Style("LinkButton") };
        more.Clicked += async (_, _) => await Navigation.PushAsync(new ServiceDetailPage(item, () => selected.IsChecked = true));

        _rows.Add(new Row(item, selected, expedite, priority, answers, fields));
        return Ui.Card(
            new HorizontalStackLayout { Spacing = 8, Children = { selected, new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { new Label { Text = Countries.Name(item.Destination), FontAttributes = FontAttributes.Bold, FontSize = 16 }, Ui.Note(item.Name) } } } },
            Ui.Note(RichContent.Text(p.Content?.Summary, p.DefaultLanguage, p.Description)),
            facts,
            Ui.Row("From", ServiceDetailPage.Money(standard, p.Currency), bold: true),
            more,
            details);
    }

    /// <summary>One requested document: its state and buttons to pick a file or take a photo.</summary>
    private FormField DocumentField(CatalogueItem item, AttachmentRequirement requirement)
    {
        var lang = item.Publication.DefaultLanguage;
        var state = Ui.Note(StateOf(item, requirement));
        var pick = new Button { Text = "Choose file", Style = Ui.Style("SecondaryButton") };
        var photo = new Button { Text = "Take photo", Style = Ui.Style("SecondaryButton"), IsVisible = MediaPicker.Default.IsCaptureSupported && requirement.Accepted.Contains("image/jpeg") };
        var field = new FormField(RichContent.Text(requirement.Label, lang, requirement.Code), new VerticalStackLayout
        {
            Spacing = 4,
            Children = { Ui.Note(RichContent.Text(requirement.Hint, lang)), state, new HorizontalStackLayout { Spacing = 8, Children = { pick, photo } } },
        }, requirement.Required, () => !requirement.Required || Has(item, requirement) ? null : "Attach this document.");
        pick.Clicked += async (_, _) => await Ui.RunAsync(this, pick, async () =>
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = RichContent.Text(requirement.Label, lang, requirement.Code), FileTypes = FileTypes(requirement) });
            if (file is not null)
            {
                await UploadAsync(item, requirement, file, state, field);
            }
        });
        photo.Clicked += async (_, _) => await Ui.RunAsync(this, photo, async () =>
        {
            if (await MediaPicker.Default.CapturePhotoAsync() is { } shot)
            {
                await UploadAsync(item, requirement, shot, state, field);
            }
        });

        return field;
    }

    /// <summary>A document counts when it was sent for this country's service, or is kept in the profile ('*').</summary>
    private bool Has(CatalogueItem item, AttachmentRequirement requirement) =>
        _uploads.Any(u => ((u.Destination == item.Destination && u.ProductCode == item.ProductCode) || u.Destination == "*") && u.RequirementCode == requirement.Code);

    private async Task UploadAsync(CatalogueItem item, AttachmentRequirement requirement, FileResult file, Label state, FormField field)
    {
        await using var stream = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        if (buffer.Length > requirement.MaxSizeKb * 1024L)
        {
            field.Fail($"The file is too large. Send one of at most {requirement.MaxSizeKb.ToString(CultureInfo.InvariantCulture)} KB.");
            return;
        }

        var mediaType = MediaTypeOf(file);
        var uploaded = await _home.UploadAttachmentAsync(item.Destination, item.ProductCode, requirement.Code, file.FileName, mediaType, buffer.ToArray(), CancellationToken.None);
        _uploads.RemoveAll(u => u.Destination == uploaded.Destination && u.ProductCode == uploaded.ProductCode && u.RequirementCode == uploaded.RequirementCode);
        _uploads.Add(uploaded);
        field.Changed();
        state.Text = StateOf(item, requirement);
        state.IsVisible = true;
    }

    private string StateOf(CatalogueItem item, AttachmentRequirement requirement)
    {
        var upload = _uploads.FirstOrDefault(u => u.Destination == item.Destination && u.ProductCode == item.ProductCode && u.RequirementCode == requirement.Code);
        var formats = string.Join(", ", requirement.Accepted.Select(ServiceDetailPage.Short));
        return upload is null
            ? $"Not attached yet · {formats}, up to {requirement.MaxSizeKb.ToString(CultureInfo.InvariantCulture)} KB"
            : $"Attached: {upload.FileName} ({(upload.SizeBytes / 1024.0).ToString("0", CultureInfo.CurrentCulture)} KB)";
    }

    internal static string MediaTypeOf(FileResult file)
    {
        if (!string.IsNullOrEmpty(file.ContentType) && file.ContentType != "application/octet-stream")
        {
            return file.ContentType;
        }

        return Path.GetExtension(file.FileName).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            _ => "image/jpeg",
        };
    }

    private static FilePickerFileType FileTypes(AttachmentRequirement requirement) => new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        [DevicePlatform.Android] = requirement.Accepted,
        [DevicePlatform.iOS] = requirement.Accepted.Select(m => m switch { "application/pdf" => "com.adobe.pdf", "image/png" => "public.png", _ => "public.jpeg" }),
    });

    private sealed record Row(CatalogueItem Item, CheckBox Selected, Switch Expedite, Switch Priority, Dictionary<string, Func<string>> Answers, List<FormField> Fields);
}
