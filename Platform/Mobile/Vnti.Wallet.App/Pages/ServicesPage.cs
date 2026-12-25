namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The member countries and what each one publishes (FR-APP-010, ADR-040): open to everyone, signed in or not. The same
/// facts as the portal's page: entries, validity, documents, and a fee only where the country charges one (ADR-074).
/// </summary>
public sealed class ServicesPage(HomeApi api) : ContentPage
{
    private bool _loaded;

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        Title = L.T("svc.title");
        if (!_loaded)
        {
            await Ui.LoadAsync(this, LoadAsync);
        }
    }

    private async Task LoadAsync()
    {
        var catalogue = await api.CatalogueAsync(CancellationToken.None);
        List<IView> children = [Ui.Heading(L.T("svc.title")), Ui.Note(L.T("svc.lead"))];
        if (catalogue.Count == 0)
        {
            children.Add(Ui.Empty(L.T("apply.noProducts")));
        }

        foreach (var country in catalogue.GroupBy(c => c.Destination).OrderBy(g => Countries.Name(g.Key), Countries.ByName))
        {
            children.Add(Ui.SectionTitle(Countries.Name(country.Key)));
            children.AddRange(country.Select(Row));
        }

        Content = Ui.Page([.. children]);
        _loaded = true;
    }

    private Border Row(CatalogueItem item)
    {
        var p = item.Publication;
        var facts = new List<string> { Entries(p), L.T("apply.validDays", ("days", p.ValidityDays)) };
        if (p.Attachments is { Count: > 0 } documents)
        {
            facts.Add(L.N("svc.documentsCount", documents.Count));
        }

        var fee = ApplicationRules.IndicativeTotal(p);
        facts.Add(fee > 0 ? L.T("svc.from", ("amount", L.Money(fee, p.Currency))) : L.T("svc.noFee"));
        return Ui.Card(
            new Label { Text = item.Name, FontAttributes = FontAttributes.Bold, FontSize = 16 },
            Ui.Note(RichContent.Text(p.Content?.Summary, p.DefaultLanguage, p.Description)),
            Ui.Chips(facts.Select(f => Ui.Chip(f))),
            Ui.Link(L.T("apply.details"), () => Navigation.PushAsync(new ServiceDetailPage(item))));
    }

    internal static string Entries(Publication p) => p.MaxEntries is { } count ? L.N("svc.entries.count", count) : L.T("svc.entries.multiple");
}
