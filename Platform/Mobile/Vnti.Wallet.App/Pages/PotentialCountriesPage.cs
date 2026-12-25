using System.Globalization;
using System.Text.RegularExpressions;
using Vnti.Wallet.Core.Research;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// "Potential member countries", the portal's public research page (ADR-080): the same data, sections and words. On a phone
/// the sections are shown one at a time, a table is a list of cards, and a country opens on a page of its own. Scores are
/// market scores of countries; the page never shows a score for a traveller.
/// </summary>
public sealed class PotentialCountriesPage : ContentPage
{
    private const string All = "*";
    private static readonly string[] Sections = ["overview", "countries", "agreements", "benchmark", "pricing"];
    private readonly HomeApi _api;
    private readonly VerticalStackLayout _body = new() { Spacing = 14 };
    private readonly HorizontalStackLayout _sections = new() { Spacing = 8 };
    private PotentialCountries? _data;

    public PotentialCountriesPage(HomeApi api)
    {
        _api = api;
        Title = L.T("pc.menu");
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_data is not null)
        {
            return;
        }

        SharedContentView? shared = null;
        try
        {
            shared = await _api.SharedContentAsync(CancellationToken.None);
        }
        catch (Exception e) when (e is HttpRequestException or HomeException or TaskCanceledException or System.Text.Json.JsonException)
        {
            // Without a connection the research built into the app is shown.
        }

        var data = await Task.Run(() => PotentialCountries.From(shared?.Content.PotentialCountries));
        _data = data;
        Content = Ui.Page(
            Ui.Hero(L.T("pc.title"), null, L.T("pc.subtitle", ("date", L.Date(data.Meta.AsOf)))),
            Ui.Note($"{L.T("pc.version", ("version", data.Meta.Version))}{(L.Language == "en" ? string.Empty : $" · {L.T("pc.contentLanguage")}")}"),
            Ui.Notice(data.Meta.Status, L.T("pc.banner"), "Warning"),
            new ScrollView { Orientation = ScrollOrientation.Horizontal, HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Content = _sections },
            _body,
            Caveats(data));
        Show("overview");
    }

    private void Show(string section)
    {
        var data = _data!;
        _sections.Children.Clear();
        foreach (var name in Sections.Where(n => n != "pricing" || data.Pricing is not null))
        {
            var button = new Button { Text = L.T($"pc.nav.{name}"), Style = name == section ? null : Ui.Style("SecondaryButton") };
            button.Clicked += (_, _) => Show(name);
            _sections.Children.Add(button);
        }

        _body.Children.Clear();
        IEnumerable<IView> views = section switch
        {
            "countries" => CountryList(data),
            "agreements" => Agreements(data),
            "benchmark" => Benchmark(data),
            "pricing" => Prices(data, data.Pricing!),
            _ => Overview(data),
        };
        foreach (var view in views)
        {
            _body.Children.Add(view);
        }
    }

    private static IEnumerable<IView> Overview(PotentialCountries data)
    {
        var first = data.FirstTier;
        var facts = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)], RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)], ColumnSpacing = 10, RowSpacing = 10 };
        (string Label, int Value)[] counts =
        [
            (L.T("pc.kpi.countries"), data.Countries.Count),
            (L.T("pc.kpi.tier1"), data.Countries.Count(c => c.Tier == first)),
            (L.T("pc.kpi.agreements"), data.Agreements.Count),
            (L.T("pc.kpi.programmes"), data.Benchmark.Programmes.Count(p => !p.IsVnti)),
        ];
        for (var i = 0; i < counts.Length; i++)
        {
            facts.Add(Ui.Card(Ui.Note(counts[i].Label), Ui.Heading(counts[i].Value.ToString(CultureInfo.InvariantCulture))), i % 2, i / 2);
        }

        yield return facts;
        yield return Ui.Card(
        [
            Ui.SectionTitle(L.T("pc.chart.title")),
            Ui.Note(L.T("pc.chart.lead")),
            Ui.Lines(data.Meta.ResearchGroups.Select(g => Research.Marked(data, g, new Label { Text = g, FontSize = 13 }))),
            .. data.Ranked.Select(c => Research.Bar(c.Name, c.Score.Total, data.HighestScore, c.Score.Total.ToString(CultureInfo.InvariantCulture), Research.ColourOf(data, c.ResearchGroup))),
        ]);
        yield return Ui.SectionTitle(L.T("pc.regions"));
        foreach (var group in data.Meta.ResearchGroups)
        {
            List<CandidateCountry> members = [.. data.Ranked.Where(c => c.ResearchGroup == group)];
            List<string> leading = [.. members.Where(c => c.Tier == first).Select(c => c.Name)];
            yield return Ui.Card(
                Research.Marked(data, group, new Label { Text = group, FontAttributes = FontAttributes.Bold, FontSize = 16 }),
                Ui.Note(L.T("pc.region.count", ("count", members.Count))),
                Ui.Fact(L.T("pc.region.top"), members.Count > 0 ? $"{members[0].Name} {members[0].Score.Total}/{data.HighestScore}" : L.T("pc.region.none")),
                Ui.Fact(L.T("pc.region.tier1"), leading.Count > 0 ? string.Join(", ", leading) : L.T("pc.region.none")));
        }

        yield return Research.List(L.T("pc.findings"), data.KeyFindings);
    }

    private IEnumerable<IView> CountryList(PotentialCountries data)
    {
        var list = new VerticalStackLayout { Spacing = 10 };
        var shown = Ui.Note(" ");
        var group = Filter("pc.filter.group", data.Meta.ResearchGroups);
        var tier = Filter("pc.filter.tier", data.Tiers);
        var proposition = Filter("pc.filter.proposition", data.Propositions);
        void Draw()
        {
            List<CandidateCountry> found = [.. data.Ranked.Where(c => Takes(group, c.ResearchGroup) && Takes(tier, c.Tier) && Takes(proposition, c.Score.PropositionType))];
            shown.Text = L.T("pc.filter.shown", ("count", found.Count), ("total", data.Countries.Count));
            list.Children.Clear();
            foreach (var country in found)
            {
                list.Children.Add(CountryCard(data, country));
            }
        }

        foreach (var filter in new[] { group, tier, proposition })
        {
            filter.Changed += (_, _) =>
            {
                Draw();
                SemanticScreenReader.Announce(shown.Text);
            };
        }

        Draw();
        return
        [
            Ui.Card(FormField.Choice(L.T("pc.filter.group"), group, required: false), FormField.Choice(L.T("pc.filter.tier"), tier, required: false), FormField.Choice(L.T("pc.filter.proposition"), proposition, required: false), shown),
            list,
            Legend(data),
        ];
    }

    private static ChoiceBox Filter(string label, IEnumerable<string> values)
    {
        var box = new ChoiceBox([new Choice(All, L.T("pc.filter.all")), .. values.Select(v => new Choice(v, v))], All);
        box.Name(L.T(label));
        return box;
    }

    private static bool Takes(ChoiceBox filter, string value) => filter.Value is null or All || filter.Value == value;

    private Border CountryCard(PotentialCountries data, CandidateCountry country) => Ui.Card(
        Research.Marked(data, country.ResearchGroup, new Label { Text = country.Name, FontAttributes = FontAttributes.Bold, FontSize = 16 }),
        Ui.Note($"{country.SubRegion} · {string.Join(", ", country.Blocs)}"),
        Ui.Row(L.T("pc.col.score"), country.Score.Total.ToString(CultureInfo.InvariantCulture), bold: true),
        Ui.Row(L.T("pc.col.withoutD2"), country.Score.TotalWithoutD2.ToString(CultureInfo.InvariantCulture)),
        Ui.Row(L.T("pc.col.depth"), Research.Depth(country.ResearchDepth)),
        Ui.Chips(Ui.Chip(country.Tier, Research.TierTone(data, country.Tier)), Ui.Chip(country.Score.PropositionType)),
        Ui.Link(L.T("pc.details.show", ("name", country.Name)), () => Navigation.PushAsync(new CandidateCountryPage(data, country))));

    private static Border Legend(PotentialCountries data)
    {
        var lines = new VerticalStackLayout { Spacing = 6 };
        foreach (var (title, entries) in new[]
        {
            ("pc.legend.labels", data.Meta.EvidenceLabels), ("pc.legend.confidence", data.Meta.Confidence), ("pc.legend.propositions", data.Meta.PropositionTypes),
            ("pc.legend.tiers", data.Meta.Tiers), ("pc.legend.depth", data.Meta.ResearchDepth),
        })
        {
            lines.Children.Add(new Label { Text = L.T(title), FontAttributes = FontAttributes.Bold, FontSize = 13 });
            foreach (var (code, meaning) in entries)
            {
                lines.Children.Add(Research.Text($"{code}: {meaning}", 13));
            }
        }

        lines.Children.Add(new Label { Text = L.T("pc.legend.dimensions"), FontAttributes = FontAttributes.Bold, FontSize = 13 });
        foreach (var dimension in data.ScoringDimensions)
        {
            lines.Children.Add(Research.Text($"{dimension.Code} {dimension.Name}", 13));
            lines.Children.Add(Research.Text(string.Join(" · ", dimension.Levels.Select(l => $"{l.Key}: {l.Value}")), 12));
        }

        return Ui.Card(Ui.Opening(L.T("pc.legend"), lines));
    }

    private static IEnumerable<IView> Agreements(PotentialCountries data)
    {
        yield return Ui.Note(L.T("pc.agreements.lead"));
        foreach (var category in data.Agreements.GroupBy(a => a.Category))
        {
            yield return Ui.SectionTitle(category.Key);
            foreach (var a in category)
            {
                yield return Ui.Card(
                [
                    new Label { Text = a.Name, FontAttributes = FontAttributes.Bold, FontSize = 16 },
                    Ui.Chips(Ui.Chip(a.RelevanceToVnti, a.RelevanceToVnti switch { "Direct" => "Primary", "Precedent" => "Success", "Constraint" => "Warning", "Context" or "Not in force" or "Indirect" => "Muted", _ => "Chip" })),
                    Research.Fact(L.T("pc.ag.how"), a.HowItSupportsVnti),
                    Research.Fact(L.T("pc.ag.status"), a.Status),
                    Research.Fact(L.T("pc.ag.region"), a.Region),
                    Research.Fact(L.T("pc.ag.participants"), a.Participants),
                    Research.Fact(L.T("pc.ag.confidence"), a.Confidence),
                    Ui.Opening(L.T("pc.ag.more"), Ui.Lines(
                    [
                        Research.Fact(L.T("pc.ag.institution"), a.Institution),
                        Research.Fact(L.T("pc.ag.information"), a.InformationExchanged),
                        Research.Fact(L.T("pc.ag.legalBasis"), a.LegalBasis),
                    ])),
                    .. Research.Sources(a.Sources),
                ]);
            }
        }
    }

    private static IEnumerable<IView> Benchmark(PotentialCountries data)
    {
        yield return Ui.Note(L.T("pc.benchmark.lead"));
        foreach (var p in data.Benchmark.Programmes)
        {
            yield return Ui.Card(
            [
                p.IsVnti ? Ui.TitleWithChip(p.Name, L.T("pc.benchmark.proposed"), "Primary") : new Label { Text = p.Name, FontAttributes = FontAttributes.Bold, FontSize = 16 },
                Research.Fact(L.T("pc.pg.operator"), p.Operator),
                Research.Fact(L.T("pc.pg.model"), p.Model),
                Research.Fact(L.T("pc.pg.countries"), p.Countries),
                Research.Fact(L.T("pc.pg.eligibility"), p.Eligibility),
                Research.Fact(L.T("pc.pg.scale"), p.Scale),
                Research.Fact(L.T("pc.pg.fee"), p.Fee),
                Research.Fact(L.T("pc.pg.validity"), p.Validity),
                Research.Fact(L.T("pc.pg.benefit"), p.Benefit),
                Research.Fact(L.T("pc.pg.visaEffect"), p.VisaEffect),
                Research.Fact(L.T("pc.pg.decisions"), p.Decisions),
                Research.Fact(L.T("pc.pg.dataModel"), p.DataModel),
                Research.Fact(L.T("pc.pg.credential"), p.Credential),
                Research.Fact(L.T("pc.pg.confidence"), p.Confidence),
                .. Research.Sources(p.Sources),
            ]);
        }

        yield return Ui.SectionTitle(L.T("pc.matrix"));
        foreach (var row in data.Benchmark.FeatureMatrix)
        {
            yield return Ui.Card(
            [
                new Label { Text = row.Feature, FontAttributes = FontAttributes.Bold },
                .. data.Benchmark.Programmes.Select(p => Research.Fact(p.Name, row.Values.GetValueOrDefault(p.Id, string.Empty))),
            ]);
        }
    }

    private static IEnumerable<IView> Prices(PotentialCountries data, Pricing pricing)
    {
        yield return Ui.Note(L.T("pc.pricing.lead"));
        yield return Ui.Notice(null, pricing.Status, "Warning");
        yield return Ui.SectionTitle(L.T("pc.pricing.feeModel"));
        foreach (var line in pricing.FeeModel)
        {
            yield return Ui.Card(
                new Label { Text = line.Line, FontAttributes = FontAttributes.Bold },
                Research.Fact(L.T("pc.pricing.setBy"), line.SetBy),
                Research.Fact(L.T("pc.pricing.paidTo"), line.PaidTo),
                Research.Fact(L.T("pc.pricing.notes"), line.Notes));
        }

        yield return Research.List(L.T("pc.pricing.revenue"), pricing.GovernmentRevenue);
        yield return Research.List(L.T("pc.pricing.principles"), pricing.Principles);
        yield return Ui.SectionTitle(L.T("pc.pricing.benchmark"));
        foreach (var fee in pricing.BenchmarkFees)
        {
            yield return Ui.Card(
            [
                new Label { Text = fee.Programme, FontAttributes = FontAttributes.Bold },
                Research.Fact(L.T("pc.pricing.fee"), fee.Fee),
                Research.Fact(L.T("pc.pricing.validity"), fee.ValidityYears is { } years ? L.T("pc.pricing.years", ("count", years)) : "–"),
                Research.Fact(L.T("pc.pricing.perYear"), fee.PerYear),
                Research.Fact(L.T("pc.pg.confidence"), data.Meta.Confidence.TryGetValue(fee.Confidence, out var meaning) ? $"{fee.Confidence}: {meaning}" : fee.Confidence),
                .. fee.Source is { Length: > 0 } source ? Research.Sources([new ResearchSource(L.T("pc.pricing.source"), source)]) : [],
            ]);
        }

        List<(string Name, decimal Usd)> costs = [.. pricing.BenchmarkFees.Where(f => f.PerYearUsd is not null).Select(f => (f.Programme, f.PerYearUsd!.Value)).OrderByDescending(f => f.Value)];
        if (costs.Count > 0)
        {
            var most = Math.Max(1, costs[0].Usd);
            yield return Ui.Card(
            [
                Ui.SectionTitle(L.T("pc.pricing.chart")),
                Ui.Note(L.T("pc.pricing.chartNote")),
                .. costs.Select(c => Research.Bar(c.Name, (double)c.Usd, (double)most, c.Usd == 0 ? L.T("pc.pricing.free") : $"USD {c.Usd.ToString("0.##", CultureInfo.InvariantCulture)}", null)),
            ]);
        }

        if (pricing.Sources is { Count: > 0 } basis)
        {
            yield return Ui.Note($"{L.T("pc.pricing.basis")}: {string.Join(" · ", basis)}");
        }
    }

    private static Border Caveats(PotentialCountries data)
    {
        List<IView> lines = [Ui.SectionTitle(L.T("pc.caveats")), .. data.Meta.Caveats.Select(Research.Item), Ui.Note(L.T("pc.footer.sources"))];
        if (data.Meta.PublicContent is { } about)
        {
            lines.Add(Research.Text(about, 12));
        }

        return Ui.Card([.. lines]);
    }
}

/// <summary>One candidate country: its score, dimension by dimension, the conclusions and the profile with its sources.</summary>
public sealed class CandidateCountryPage : ContentPage
{
    public CandidateCountryPage(PotentialCountries data, CandidateCountry country)
    {
        Title = country.Name;
        List<IView> children =
        [
            Ui.Hero(country.Name, country.ResearchGroup, $"{L.T("pc.col.score")}: {country.Score.Total} · {country.Tier}"),
            Ui.SectionTitle(L.T("pc.details.conclusions")),
            .. country.Conclusions.Select(c => Ui.Card(Research.Text(c, 15))),
            Ui.SectionTitle(L.T("pc.details.scores")),
        ];
        foreach (var dimension in data.ScoringDimensions)
        {
            if (country.Score.Dimensions.TryGetValue(dimension.Code, out var score))
            {
                children.Add(Ui.Card(
                [
                    Research.Bar($"{dimension.Code} {dimension.Name}{(score.LowConfidence ? " *" : string.Empty)}", score.Score, 5, $"{score.Score}/5", Research.ColourOf(data, country.ResearchGroup)),
                    .. dimension.Levels.TryGetValue(score.Score.ToString(CultureInfo.InvariantCulture), out var level) ? [Ui.Note(level)] : Array.Empty<IView>(),
                    Research.Text(score.Justification, 14),
                    .. Research.Sources(score.Sources),
                ]));
            }
        }

        children.Add(Ui.Note(L.T("pc.details.lowConfidence")));
        children.Add(Ui.SectionTitle(L.T("pc.details.profile")));
        foreach (var field in data.ProfileFields)
        {
            var finding = country.Profile.GetValueOrDefault(field);
            List<IView> lines = [new Label { Text = Research.FieldName(field), FontAttributes = FontAttributes.Bold }];
            if (finding is { IsResearched: true })
            {
                lines.Add(Research.Text(finding.Finding, 14));
            }
            else
            {
                lines.Add(Ui.Note(L.T("pc.details.notResearched")));
            }

            if (finding is not null)
            {
                lines.AddRange(finding.Labels.Select(l => Meaning(l, data.Meta.EvidenceLabels)));
                lines.AddRange(finding.Confidence.Distinct().Select(c => Meaning(c, data.Meta.Confidence)));
                lines.AddRange(Research.Sources(finding.Sources));
            }

            children.Add(Ui.Card([.. lines]));
        }

        Content = Ui.Page([.. children]);
    }

    private static Label Meaning(string code, Dictionary<string, string> legend) => Research.Text(legend.TryGetValue(code, out var meaning) ? $"{code}: {meaning}" : code, 12);
}

/// <summary>How the research pages draw text, bars and sources. The research is in English in every language of the app.</summary>
internal static partial class Research
{
    // The portal's colours of the research groups, in the order of the groups.
    private static readonly string[] Groups = ["#257de0", "#f47230", "#00b894", "#f2a600", "#ee7fac", "#008a17", "#7a5af5", "#8c8c8c"];

    public static Color ColourOf(PotentialCountries data, string group) => Color.FromArgb(Groups[Math.Clamp(data.Meta.ResearchGroups.ToList().IndexOf(group), 0, Groups.Length - 1)]);

    public static string TierTone(PotentialCountries data, string tier) => data.Meta.Tiers.Keys.ToList().IndexOf(tier) switch { 0 => "Primary", 1 => "Chip", _ => "Muted" };

    public static string Depth(string depth) => depth switch { "screening" => L.T("pc.screening"), "full" => L.T("pc.full"), _ => depth };

    /// <summary>A profile field by its text, or its key split into words when the research has a new one.</summary>
    public static string FieldName(string key)
    {
        if (L.Texts.Has($"pc.field.{key}"))
        {
            return L.T($"pc.field.{key}");
        }

        var words = WordStart().Replace(key, "$1 $2");
        return words.Length == 0 ? key : $"{char.ToUpperInvariant(words[0])}{words[1..]}";
    }

    public static Label Text(string? text, double size)
    {
        var label = new Label { FontSize = size, FlowDirection = FlowDirection.LeftToRight };
        var parts = PotentialCountries.Parts(text);
        if (parts.All(p => p.Link is null))
        {
            label.Text = string.Concat(parts.Select(p => p.Text));
            return label;
        }

        var words = new FormattedString();
        foreach (var part in parts)
        {
            var span = new Span { Text = part.Text };
            if (part.Link is { } link)
            {
                span.SetDynamicResource(Span.TextColorProperty, "Primary");
                span.TextDecorations = TextDecorations.Underline;
                var tap = new TapGestureRecognizer();
                tap.Tapped += async (_, _) => await OpenAsync(link);
                span.GestureRecognizers.Add(tap);
            }

            words.Spans.Add(span);
        }

        label.FormattedText = words;
        return label;
    }

    public static VerticalStackLayout Fact(string label, string? value) => new() { Spacing = 1, Children = { Ui.Note(label), Text(value, 14) } };

    public static IView Item(string text)
    {
        var row = new Grid { FlowDirection = FlowDirection.LeftToRight, ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)], ColumnSpacing = 8 };
        row.Add(new Label { Text = "•" }, 0, 0);
        row.Add(Text(text, 14), 1, 0);
        return row;
    }

    public static Border List(string title, IEnumerable<string> items) => Ui.Card([Ui.SectionTitle(title), .. items.Select(Item)]);

    public static IEnumerable<IView> Sources(IEnumerable<ResearchSource> sources) => sources.Select(s =>
    {
        var link = Ui.Link(s.Title, () => OpenAsync(s.Url));
        link.FontSize = 13;
        link.HorizontalOptions = LayoutOptions.Start;
        link.LineBreakMode = LineBreakMode.WordWrap;
        return link;
    });

    /// <summary>A line with the colour of its research group in front.</summary>
    public static Grid Marked(PotentialCountries data, string group, Label text)
    {
        var row = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)], ColumnSpacing = 8 };
        row.Add(new BoxView { Color = ColourOf(data, group), WidthRequest = 10, HeightRequest = 10, CornerRadius = 2, VerticalOptions = LayoutOptions.Center }, 0, 0);
        row.Add(text, 1, 0);
        return row;
    }

    /// <summary>A name with its value, over a bar as long as the value's part of the most there is.</summary>
    /// <param name="colour">The bar's colour; null for the country's own.</param>
    public static VerticalStackLayout Bar(string name, double value, double most, string words, Color? colour)
    {
        var part = Math.Clamp(value / most, 0, 1);
        var track = new Grid { HeightRequest = 8, ColumnDefinitions = [new ColumnDefinition(new GridLength(part, GridUnitType.Star)), new ColumnDefinition(new GridLength(1 - part, GridUnitType.Star))] };
        track.Themed(VisualElement.BackgroundColorProperty, "SurfaceVariant");
        AutomationProperties.SetIsInAccessibleTree(track, false);
        var bar = new BoxView { CornerRadius = 2 };
        if (colour is null)
        {
            bar.SetDynamicResource(BoxView.ColorProperty, "Primary");
        }
        else
        {
            bar.Color = colour;
        }

        track.Add(bar, 0, 0);
        return new VerticalStackLayout { Spacing = 3, Children = { Ui.Row(name, words), track } };
    }

    /// <summary>A source opens in the phone's browser.</summary>
    private static async Task OpenAsync(string link)
    {
        if (Uri.TryCreate(link, UriKind.Absolute, out var address) && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp))
        {
            await Launcher.Default.OpenAsync(address);
        }
    }

    [GeneratedRegex("([a-z])([A-Z])")]
    private static partial Regex WordStart();
}
