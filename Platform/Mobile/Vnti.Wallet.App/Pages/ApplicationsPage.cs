using System.Text.Json;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The traveller's applications, one card each with its countries, its status and what waits for the traveller (Ahmad,
/// 29 December 2026, ADR-088). What each country decides is on the application's own page.
/// </summary>
public sealed class ApplicationsPage : LivePage
{
    private readonly HomeApi _api;
    private readonly IServiceProvider _services;
    private readonly VerticalStackLayout _body = new() { Spacing = 14 };
    private bool _canAdd;
    private bool _hasAll;
    private string? _shown;

    public ApplicationsPage(HomeApi api, IServiceProvider services)
    {
        _api = api;
        _services = services;
        Title = L.T("nav.applications");
        Content = Pulled(_body);
    }

    /// <summary>An application was just sent or paid: the page opens it by itself, once.</summary>
    internal static bool OpenCurrent { get; set; }

    protected override async Task LoadAsync()
    {
        var ct = CancellationToken.None;
        var submissions = _api.SubmissionsAsync(ct);
        var catalogue = _api.CatalogueAsync(ct);
        var countries = _api.CountryProfilesAsync(ct);
        var first = _api.FirstApprovalAsync(ct);
        await Task.WhenAll(submissions, catalogue, countries, first);
        var open = (await submissions).FirstOrDefault(s => s.Open);
        // ADR-096: countries are added on the card of the open application; there is no tab for it.
        var addable = open is { IsDraft: false };
        _canAdd = addable && ApplicationRules.Offered(await catalogue, await countries, await first, ApplicationRules.Included(open)).Count > 0;
        _hasAll = addable && !_canAdd;
        _shown = null;
        Show(await submissions);
        if (OpenCurrent && open is not null)
        {
            OpenCurrent = false;
            Dispatcher.Dispatch(async () => await OpenAsync(open));
        }
    }

    protected override async Task LookAgainAsync() => Show(await _api.SubmissionsAsync(CancellationToken.None, quiet: true));

    private Task OpenAsync(SubmissionView sub) => Navigation.PushAsync(new ApplicationPage(_services, sub.Id));

    private void Show(IReadOnlyList<SubmissionView> submissions)
    {
        Watch(submissions.Any(ApplicationPage.Moves));
        var state = JsonSerializer.Serialize(new { submissions, confirming = submissions.SelectMany(s => s.Applications).Where(ApplicationPage.IsConfirming).Select(d => d.Id) });
        if (state == _shown)
        {
            return;
        }

        _shown = state;
        List<IView> views = [Ui.Hero(L.T("applications.title"), null, L.T("applications.lead"))];
        if (submissions.All(s => !s.Open))
        {
            views.Add(Ui.Pressed(new Button { Text = L.T("applications.new") }, () => Navigation.PushAsync(_services.GetRequiredService<ApplicationFlowPage>())));
        }

        if (submissions.Count == 0)
        {
            views.Add(Ui.Empty(L.T("applications.none")));
        }
        else
        {
            views.AddRange(submissions.OrderByDescending(s => s.Open).ThenByDescending(s => s.CreatedAt).Select(Line));
            views.Add(Ui.Note(L.T("applications.oneRule")));
        }

        if (submissions.SelectMany(s => s.Applications).Any(d => d.Status == "Granted"))
        {
            views.Add(Ui.Card(
                Ui.Pressed(new Button { Text = L.T("applications.card"), Style = Ui.Style("SecondaryButton") }, () => Shell.Current.GoToAsync(AppShell.Card)),
                Ui.Opening(L.T("applications.walletReset.title"), SettingsPage.LostPhone(this, _api))));
        }

        _body.Children.Clear();
        foreach (var view in views)
        {
            _body.Children.Add(view);
        }
    }

    private Border Line(SubmissionView sub)
    {
        var (status, tone) = ApplicationPage.StatusOf(sub);
        var open = Ui.Pressed(new Button { Text = L.T("applications.open"), Style = Ui.Style("SecondaryButton") }, () => OpenAsync(sub));
        var waiting = ApplicationRules.Waiting(sub, DateTimeOffset.UtcNow).Where(w => !ApplicationPage.IsConfirming(w.Line)).Select(w => L.T($"applications.waiting.{w.Kind}", ("country", Countries.Name(w.Line.Destination)))).Distinct().ToList();
        List<IView> rows =
        [
            Ui.TitleWithChip(L.T("applications.of", ("when", L.Date(sub.CreatedAt))), status, tone),
            Ui.Note(L.Join(ApplicationRules.CountriesOf(sub).Select(Countries.Name))),
        ];
        if (waiting.Count > 0)
        {
            rows.Add(Ui.Notice(null, string.Join("\n", waiting), "Warning"));
        }

        rows.AddRange(ApplicationPage.Changes(sub));
        if (sub.Open && _hasAll)
        {
            rows.Add(Ui.Note(L.T("applications.allCountries")));
        }

        rows.Add(open);
        if (sub.Open && _canAdd)
        {
            rows.Add(Ui.Pressed(new Button { Text = L.T("applications.addCountry") }, () => Navigation.PushAsync(_services.GetRequiredService<ApplyPage>())));
        }

        var card = Ui.Card([.. rows]);
        card.Tapped(() => OpenAsync(sub));
        return card;
    }
}
