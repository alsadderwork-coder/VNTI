namespace Vnti.Wallet.App.Pages;

/// <summary>
/// ADR-098: the consent in one line, without which nothing is sent. What it covers is on the terms page, whose version goes
/// with the application; when the operator published another text meanwhile, the traveller is asked again.
/// </summary>
internal sealed class Consent
{
    private readonly HomeApi _api;
    private readonly CheckBox _box = new();
    private int _version;

    /// <param name="terms">The terms in force; without them the built-in demo text, version 0, shows.</param>
    public Consent(Page page, HomeApi api, SharedTerms? terms)
    {
        _api = api;
        _version = terms?.Version ?? 0;
        var words = new FormattedString();
        // The links open the terms; the other words tick the box. Every part has its own tap, or one tap would do both.
        foreach (var part in L.T("consent.text").Split('{', '}').Where(p => p.Length > 0))
        {
            var link = part is "terms" or "data";
            var span = new Span { Text = link ? L.T($"consent.{part}") : part };
            var tap = new TapGestureRecognizer();
            if (link)
            {
                span.TextDecorations = TextDecorations.Underline;
                span.FontAttributes = FontAttributes.Bold;
                span.Themed(Span.TextColorProperty, "Primary");
                tap.Tapped += async (_, _) => await Ui.RunAsync(page, null, () => TermsPage.OpenAsync(page, api));
            }
            else
            {
                tap.Tapped += (_, _) => _box.IsChecked = !_box.IsChecked;
            }

            span.GestureRecognizers.Add(tap);
            words.Spans.Add(span);
        }

        var star = new Span { Text = " *", FontAttributes = FontAttributes.Bold };
        words.Spans.Add(star.Themed(Span.TextColorProperty, "Danger"));
        SemanticProperties.SetDescription(_box, L.T("app.a11y.required", ("label", L.T("consent.text", ("terms", L.T("consent.terms")), ("data", L.T("consent.data"))))));
        var row = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)], ColumnSpacing = 6 };
        _box.VerticalOptions = LayoutOptions.Start;
        row.Add(_box, 0, 0);
        row.Add(new Label { FormattedText = words, FontSize = 15, VerticalOptions = LayoutOptions.Center }, 1, 0);
        Field = new FormField(null, row, required: true, () => _box.IsChecked ? null : L.T("apply.consentRequired"));
    }

    public FormField Field { get; }

    /// <summary>Sends with the version that was agreed to; false when the terms changed, and the box is then open again.</summary>
    public async Task<bool> SendAsync(Page page, Func<int, Task> send)
    {
        try
        {
            await send(_version);
            return true;
        }
        catch (HomeException e) when (e.Code == "terms-changed")
        {
            _version = (await _api.SharedContentAsync(CancellationToken.None))?.Content.Terms?.Version ?? 0;
            _box.IsChecked = false;
            await page.DisplayAlertAsync(L.T("terms.title"), L.T("consent.changed"), L.T("app.ok"));
            return false;
        }
    }
}

/// <summary>ADR-098: the terms the operator published, or the built-in text for tests, over the page that asks for them.</summary>
internal sealed class TermsPage : ContentPage
{
    private TermsPage(SharedTerms? terms)
    {
        Title = L.T("terms.title");
        ToolbarItems.Add(new ToolbarItem(L.T("ui.close"), null, async () => await Ui.CloseOverAsync(this)));
        var published = terms is null ? string.Empty : L.Pick(terms.Text);
        List<IView> views = [Ui.Chips(published.Length > 0 ? Ui.Chip(L.T("terms.version", ("version", terms!.Version))) : Ui.Chip(L.T("terms.demoBadge"), "Warning"))];
        foreach (var (heading, text) in ApplicationRules.TermsBlocks(published.Length > 0 ? published : L.T("terms.demo")))
        {
            var label = heading ? Ui.SectionTitle(text) : new Label { Text = text, FontSize = 15, LineHeight = 1.3 };
            if (heading)
            {
                label.Margin = new Thickness(0, 8, 0, 0);
                SemanticProperties.SetHeadingLevel(label, SemanticHeadingLevel.Level2);
            }

            views.Add(label);
        }

        Content = Ui.Plain([.. views]);
    }

    protected override bool OnBackButtonPressed()
    {
        _ = Ui.CloseOverAsync(this);
        return true;
    }

    public static async Task OpenAsync(Page from, HomeApi api) =>
        await Ui.OpenOverAsync(from.Navigation, new TermsPage((await api.SharedContentAsync(CancellationToken.None))?.Content.Terms));
}
