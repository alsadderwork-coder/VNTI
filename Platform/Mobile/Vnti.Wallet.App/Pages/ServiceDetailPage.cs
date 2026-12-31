namespace Vnti.Wallet.App.Pages;

/// <summary>
/// One member country's service as that country published it (ADR-040): what it is, who can apply, the documents, the
/// questions and the fees, in the reader's language or another one the country wrote. The content is the country's; the
/// app only draws it.
/// </summary>
public sealed class ServiceDetailPage : ContentPage
{
    private readonly CatalogueItem _item;

    public ServiceDetailPage(CatalogueItem item)
    {
        _item = item;
        Title = Countries.Name(item.Destination);
        CountryLook.Dress(this, item.Destination);
        Show(L.Language);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        CountryLook.Dress(this, _item.Destination);
    }

    private Publication Service => _item.Publication;

    private string Main => Service.DefaultLanguage ?? "en";

    private void Show(string language)
    {
        var p = Service;
        string Words(Dictionary<string, string>? values, string fallback = "") => RichContent.Text(values, Main, fallback, language);
        var fee = ApplicationRules.IndicativeTotal(p);
        List<IView> children =
        [
            Ui.Hero(_item.Name, Countries.Name(_item.Destination), Words(p.Content?.Summary, p.Description)),
            Languages(language),
            Ui.Card(
                Ui.Row(L.T("svc.entries"), ServicesPage.Entries(p)),
                Ui.Row(L.T("svc.validity"), L.T("svc.days", ("count", p.ValidityDays))),
                Ui.Row(L.T("svc.maxStay"), L.T("svc.days", ("count", p.MaxStayDays))),
                Ui.Row(L.T("svc.fee"), fee > 0 ? L.Money(fee, p.Currency) : L.T("svc.noFee"))),
        ];
        if (p.Kind == "laneEnrolment")
        {
            children.Add(Ui.Notice(null, L.T("apply.laneEnrolment")));
        }

        foreach (var (key, doc) in new[] { ("eligibility", p.Content?.Eligibility), ("howToApply", p.Content?.HowToApply), ("processing", p.Content?.Processing) })
        {
            if (RichContent.Section(L.T($"svc.content.{key}"), doc, Main, language) is { } section)
            {
                children.Add(section);
            }
        }

        if (p.Targets is { StandardHours: not null } or { ExpeditedHours: not null })
        {
            children.Add(Ui.Note(L.T("svc.targets", ("standard", p.Targets.StandardHours?.ToString() ?? "-"), ("expedited", p.Targets.ExpeditedHours?.ToString() ?? "-"))));
        }

        children.Add(Documents(Words));
        if (p.Content?.Faq is { Count: > 0 } faq)
        {
            children.Add(Ui.Card([Ui.SectionTitle(L.T("svc.faq")), .. faq.Select(q => Ui.Opening(
                Words(q.Question),
                RichContent.View(Core.Content.RichBlocks.Pick(q.Answer, language, Main), RichContent.ShownLanguage(q.Answer, Main, language))))]));
        }

        children.Add(Fees(Words));
        children.Add(Apply());
        Content = Ui.Page([.. children]);
    }

    /// <summary>ADR-040: a country may write its content in more languages than the app speaks.</summary>
    private FlexLayout Languages(string current)
    {
        var c = Service.Content;
        List<string> written = [.. new IEnumerable<string>?[] { [Main], c?.Summary?.Keys, c?.Eligibility?.Keys, c?.HowToApply?.Keys, c?.Processing?.Keys }.OfType<IEnumerable<string>>().SelectMany(k => k).Distinct()];
        var shown = written.Contains(current) ? current : Main;
        var row = Ui.Chips(written.Select(l => Ui.Chip(L.NameOf(l), l == shown ? "Success" : "Chip").Tapped(() =>
        {
            Show(l);
            return Task.CompletedTask;
        })));
        row.IsVisible = written.Count > 1;
        SemanticProperties.SetDescription(row, L.T("svc.contentLanguage"));
        return row;
    }

    private Border Documents(Func<Dictionary<string, string>?, string, string> words)
    {
        if (Service.Attachments is not { Count: > 0 } documents)
        {
            return Ui.Card(Ui.SectionTitle(L.T("svc.documents")), Ui.Note(L.T("svc.noDocuments")));
        }

        return Ui.Card(
        [
            Ui.SectionTitle(L.T("svc.documents")),
            .. documents.Select(d => new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    Ui.TitleWithChip(words(d.Label, d.Code), L.T(d.Required ? "svc.required" : "svc.optional"), d.Required ? "Warning" : "Chip"),
                    Ui.Note(words(d.Hint, string.Empty)),
                    Ui.Note(FileRule(d.Accepted, d.MaxSizeKb)),
                },
            }),
            Ui.Note(L.T("svc.documentsPrivacy", ("country", Countries.Name(_item.Destination)))),
        ]);
    }

    /// <summary>ADR-074: the one application fee goes to the country that holds the profile; most destinations charge nothing here.</summary>
    private Border Fees(Func<Dictionary<string, string>?, string, string> words)
    {
        var p = Service;
        var expedited = new CheckBox();
        List<IView> rows = [Ui.SectionTitle(L.T("svc.fees", ("currency", p.Currency)))];
        if (ApplicationRules.IndicativeTotal(p, expedited: true) > 0)
        {
            if (p.ExpediteAvailable)
            {
                rows.Add(Ui.Tick(expedited, L.T("apply.expedite")));
            }

            foreach (var fee in p.Fees)
            {
                var extra = fee.AppliesWhen == "expedited";
                rows.Add(Ui.Row(extra ? $"{words(fee.Labels, fee.Label)} {L.T("apply.ifExpedited")}" : words(fee.Labels, fee.Label), L.Money(fee.Amount, p.Currency), muted: extra));
                rows.Add(Ui.Note(words(fee.Description, string.Empty)));
                rows.Add(Ui.Note(fee.TaxRatePercent is { } rate ? L.T("svc.taxIncluded", ("rate", rate)) : string.Empty));
                rows.Add(Ui.Note(fee.ExemptNationalities is { Count: > 0 } exempt ? L.T("svc.exempt", ("list", L.Join(exempt.Select(Countries.Name)))) : string.Empty));
            }

            if (p.PlatformFee is { } platform)
            {
                rows.Add(Following(platform.Label, false, fast => (fast ? platform.ExpeditedAmount : null) ?? platform.Amount));
            }

            rows.Add(Following(L.T("apply.total"), true, fast => ApplicationRules.IndicativeTotal(p, fast)));
        }
        else
        {
            rows.Add(new Label { Text = L.T("svc.noFeeLong") });
        }

        rows.Add(Ui.Note(L.T("svc.feeNote")));
        return Ui.Card([.. rows]);

        // An amount that follows the expedited tick.
        ContentView Following(string label, bool bold, Func<bool, decimal> amount)
        {
            var line = new ContentView();
            void Show() => line.Content = Ui.Row(label, L.Money(amount(expedited.IsChecked), p.Currency), bold);
            expedited.CheckedChanged += (_, _) => Show();
            Show();
            return line;
        }
    }

    private Button Apply() => Shell.Current is AppShell shell
        ? Ui.Pressed(new Button { Text = L.T("svc.apply") }, async () =>
        {
            await Navigation.PopAsync(animated: false);
            await (shell.Applied ? shell.AddCountryAsync() : shell.GoToAsync(AppShell.Flow));
        })
        : Ui.Pressed(new Button { Text = L.T("svc.registerToApply") }, () => Navigation.PopToRootAsync());

    internal static string FileRule(IEnumerable<string> types, int maxSizeKb) =>
        L.T("svc.fileRule", ("types", PickedFiles.Names(types)), ("size", Math.Round(maxSizeKb / 1024m, 1)));
}
