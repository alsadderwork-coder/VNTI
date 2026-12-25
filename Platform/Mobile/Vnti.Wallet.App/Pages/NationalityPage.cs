namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The first screen (ADR-051 decision 1, ADR-078): the nationality, which is required, then Login or Create account. A
/// member's citizen keeps the profile with their own country; anyone else also chooses the member country they are applying
/// to, among those that take citizens of other countries, and gives their nationality with the account.
/// </summary>
public sealed class NationalityPage : ContentPage
{
    private readonly HomeApi _api;
    private readonly Picker _nationality = new() { Title = L.T("home.start.placeholder") };
    private readonly ChoiceBox _applyingTo = new([]);
    private readonly VerticalStackLayout _hosting;
    private readonly Border _noHosts = Ui.Notice(null, L.T("start.noHosts"), "Warning");
    private readonly Label _hint = Ui.Note(L.T("app.first.prompt"));
    private readonly Button _login = new() { Text = L.T("app.first.login"), IsEnabled = false };
    private readonly Button _create = new() { Text = L.T("nav.register"), IsEnabled = false, Style = Ui.Style("SecondaryButton") };
    private readonly Border _card;
    private readonly VerticalStackLayout _notices = new() { Spacing = 8, Margin = new Thickness(16, 20, 16, 0), IsVisible = false };
    private IReadOnlyList<Member> _members = [];
    private NationalityChoice _choice = NationalityChoice.None;
    private bool _filling;
    private bool _entered;

    public NationalityPage(HomeApi api)
    {
        _api = api;
        Title = "VNTI";
        Background = Ui.BrandGradient;
        NavigationPage.SetHasNavigationBar(this, false);

        var applyingToField = FormField.Choice(L.T("start.hostTitle"), _applyingTo, hint: L.T("start.hostLead"));
        _hosting = new VerticalStackLayout { Spacing = 8, IsVisible = false, Children = { applyingToField, _noHosts, Ui.Note(L.T("start.residentHint")) } };
        _noHosts.IsVisible = false;

        _nationality.SelectedIndexChanged += (_, _) => NationalityChanged();
        _applyingTo.Changed += (_, _) => Apply(_choice with { ApplyingTo = _applyingTo.Value });
        _login.Clicked += async (_, _) => await Navigation.PushAsync(new LoginPage(api, _choice));
        _create.Clicked += async (_, _) => await Navigation.PushAsync(new CreateAccountPage(api, _choice));

        _card = Ui.Card(
            new FormField(L.T("app.first.nationality"), _nationality, required: true, () => null),
            _hosting,
            _hint,
            _login,
            _create);
        _card.Margin = new Thickness(16, 28, 16, 12);
        var language = OnBrand(L.Other.Name, () => App.Root.ChangeLanguageAsync());
        SemanticProperties.SetDescription(language, $"{L.T("nav.language")}: {L.Other.Name}");
        language.HorizontalOptions = LayoutOptions.End;
        language.Margin = new Thickness(0, 44, 12, 0);
        var stack = new VerticalStackLayout
        {
            Children =
            {
                new Grid { Children = { new BrandHeader(), language } },
                new Label { Text = L.T("auth.lead"), FontSize = 15, TextColor = Colors.White.WithAlpha(0.9f), HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(32, 10, 32, 0) },
                _notices,
                _card,
                OnBrand(L.T("home.how"), () => Navigation.PushAsync(new HowItWorksPage(api))),
                OnBrand(L.T("nav.services"), () => Navigation.PushAsync(new ServicesPage(api))),
                OnBrand(L.T("pc.menu"), () => Navigation.PushAsync(new PotentialCountriesPage(api))),
            },
        };
        language.VerticalOptions = LayoutOptions.Start;
#if DEBUG
        stack.Children.Add(TestServer());
#endif
        stack.Children.Add(new BoxView { HeightRequest = 32, Color = Colors.Transparent });
        Content = new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { new ScrollView { Content = stack }, Ui.Ribbon() } };
        // Someone who signed in on this phone before finds their choice again; a first visit starts with none.
        Fill(AppSettings.LastNationality);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_entered)
        {
            return;
        }

        _entered = true;
        await Ui.EnterAsync(_card);
        if (await MemberDirectory.RefreshAsync(_api))
        {
            Fill(_choice.Nationality ?? AppSettings.LastNationality);
        }

        await ShowNoticesAsync();
    }

    /// <summary>The operator's notices above the first step, as on the portal's home page (ADR-073); none without a connection.</summary>
    private async Task ShowNoticesAsync()
    {
        try
        {
            foreach (var notice in HowItWorksPage.Notices((await _api.SharedContentAsync(CancellationToken.None, quiet: true))?.Content))
            {
                _notices.Children.Add(notice);
            }

            _notices.IsVisible = _notices.Children.Count > 0;
        }
        catch (Exception e) when (e is HttpRequestException or HomeException or TaskCanceledException or System.Text.Json.JsonException)
        {
            // The first screen works without them.
        }
    }

    private static Button OnBrand(string text, Func<Task> run)
    {
        var link = Ui.Link(text, run);
        link.TextColor = Colors.White.WithAlpha(0.92f);
        return link;
    }

    /// <summary>Shows the member countries, keeping what is selected when it is still among them.</summary>
    private void Fill(string? selected)
    {
        var host = _choice.ApplyingTo;
        _filling = true;
        _members = MemberDirectory.Current;
        _nationality.Items.Clear();
        foreach (var member in _members)
        {
            _nationality.Items.Add(Countries.Name(member.Country));
        }

        _nationality.Items.Add(L.T("start.other"));
        _nationality.SelectedIndex = selected == NationalityChoice.Other ? _members.Count : _members.ToList().FindIndex(m => m.Country == selected);
        _filling = false;
        NationalityChanged();
        if (host is not null)
        {
            _applyingTo.Set(host);
        }
    }

    private void NationalityChanged()
    {
        if (_filling)
        {
            return;
        }

        var index = _nationality.SelectedIndex;
        Apply(NationalityChoice.Of(index < 0 ? null : index < _members.Count ? _members[index].Country : NationalityChoice.Other));
        var hosts = _members.Where(m => m.HostsOthers).Select(m => new Choice(m.Country, Countries.Name(m.Country))).ToList();
        _applyingTo.Use(hosts, null);
        _applyingTo.IsVisible = hosts.Count > 0;
        _noHosts.IsVisible = hosts.Count == 0;
        if (_choice.AsksWhereToApply && AppSettings.LastNationality == NationalityChoice.Other)
        {
            _applyingTo.Set(AppSettings.HomeCountry);
        }
    }

    private void Apply(NationalityChoice choice)
    {
        _choice = choice;
        CountryLook.Use(choice.HomeCountry);
        _hosting.IsVisible = choice.AsksWhereToApply;
        _login.IsEnabled = _create.IsEnabled = choice.IsComplete;
        _hint.IsVisible = !choice.IsComplete;
        _hint.Text = L.T(choice.AsksWhereToApply ? "app.first.promptHost" : "app.first.prompt");
    }

#if DEBUG
    /// <summary>Test builds only, in English only: where the local stack is, reachable before anyone has signed in.</summary>
    private Button TestServer()
    {
        var button = new Button { Style = Ui.Style("LinkButton"), TextColor = Colors.White.WithAlpha(0.85f), HorizontalOptions = LayoutOptions.Center, FontSize = 13 };
        void Describe() => button.Text = $"Test build · server {AppSettings.TestHost} · Change";
        Describe();
        button.Clicked += async (_, _) =>
        {
            var typed = await DisplayPromptAsync("Test server", "The computer that runs the test stack: localhost for a phone on the cable (adb reverse), 10.0.2.2 for the emulator, or the computer's address on your network. Leave it empty for the default.", "Save", "Cancel", initialValue: AppSettings.TestHost);
            if (typed is null)
            {
                return;
            }

            if (typed.Trim().Length > 0 && Uri.CheckHostName(typed.Trim()) == UriHostNameType.Unknown)
            {
                await DisplayAlertAsync("Test server", "Enter only the name or address, without http:// and without a port.", "OK");
                return;
            }

            AppSettings.TestHost = typed.Trim();
            Describe();
            if (await MemberDirectory.RefreshAsync(_api))
            {
                Fill(_choice.Nationality);
            }
        };
        return button;
    }
#endif
}
