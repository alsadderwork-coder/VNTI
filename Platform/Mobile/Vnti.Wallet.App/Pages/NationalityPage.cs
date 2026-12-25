using Vnti.Wallet.App.Services;
using Vnti.Wallet.Core.Forms;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The first screen (ADR-051 decision 1, ADR-078): the nationality, which is required, then Login or Create account. A
/// member's citizen keeps the profile with their own country; anyone else also chooses the member country they are applying
/// to, among those that take citizens of other countries.
/// </summary>
public sealed class NationalityPage : ContentPage
{
    private const string Prompt = "Select your nationality to continue.";
    private readonly HomeApi _api;
    private readonly Picker _nationality = new() { Title = "Select your nationality" };
    private readonly Picker _applyingTo = new() { Title = "Select a country" };
    private readonly FormField _applyingToField;
    private readonly Label _hint = Ui.Note(Prompt);
    private readonly Button _login = new() { Text = "Login", IsEnabled = false };
    private readonly Button _create = new() { Text = "Create account", IsEnabled = false, Style = Ui.Style("SecondaryButton") };
    private readonly Border _card;
    private List<string> _hosts = [];
    private NationalityChoice _choice = NationalityChoice.None;
    private bool _entered;

    public NationalityPage(HomeApi api, Action signedIn)
    {
        _api = api;
        Title = "VNTI";
        Background = Ui.BrandGradient;
        NavigationPage.SetHasNavigationBar(this, false);

        foreach (var member in AppSettings.Members)
        {
            _nationality.Items.Add(Countries.Name(member.Country));
        }

        _nationality.Items.Add("Another country");
        _applyingToField = FormField.Choice("Country you are applying to", _applyingTo, "Select the country you are applying to.",
            hint: "This country checks your identity, keeps your profile, is part of every application you make and decides first.");
        _applyingToField.IsVisible = false;

        _nationality.SelectedIndexChanged += async (_, _) => await NationalityChangedAsync();
        _applyingTo.SelectedIndexChanged += (_, _) => Apply(_choice with { ApplyingTo = _applyingTo.SelectedIndex >= 0 && _applyingTo.SelectedIndex < _hosts.Count ? _hosts[_applyingTo.SelectedIndex] : null });
        _login.Clicked += async (_, _) => await Navigation.PushAsync(new LoginPage(api, _choice, signedIn));
        _create.Clicked += async (_, _) => await Navigation.PushAsync(new CreateAccountPage(api, _choice, signedIn));

        _card = Ui.Card(
            FormField.Choice("Please select your nationality", _nationality, Prompt),
            _applyingToField,
            _hint,
            _login,
            _create);
        _card.Margin = new Thickness(16, 28, 16, 48);
        var stack = new VerticalStackLayout
        {
            Children =
            {
                new BrandHeader(),
                new Label { Text = "One verified profile and one application. Each member country decides under its own law.", FontSize = 15, TextColor = Colors.White.WithAlpha(0.9f), HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(32, 10, 32, 0) },
                _card,
            },
        };
#if DEBUG
        stack.Children.Add(TestServer());
#endif
        Content = new Grid { SafeAreaEdges = SafeAreaEdges.None, Children = { new ScrollView { Content = stack } } };

        // Someone who signed in on this phone before finds their choice again; a first visit starts with none.
        if (AppSettings.LastNationality is { } last)
        {
            _nationality.SelectedIndex = last == NationalityChoice.Other ? AppSettings.Members.Count : AppSettings.Members.ToList().FindIndex(m => m.Country == last);
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_entered)
        {
            _entered = true;
            await Ui.EnterAsync(_card);
        }
    }

    private async Task NationalityChangedAsync()
    {
        var index = _nationality.SelectedIndex;
        Apply(NationalityChoice.Of(index < 0 ? null : index < AppSettings.Members.Count ? AppSettings.Members[index].Country : NationalityChoice.Other));
        if (!_choice.AsksWhereToApply)
        {
            return;
        }

        // The member list as a home publishes it says which members take citizens of other countries. Without an answer
        // every member is offered, and a member that does not take them refuses at sign-up.
        var hosts = AppSettings.Members.Select(m => m.Country).ToList();
        try
        {
            var profiles = await _api.CountryProfilesAsync(CancellationToken.None);
            var taking = profiles.Where(p => p.Participation == "full" && p.AcceptsNonMemberNationals != false).Select(p => p.Country).ToHashSet();
            if (taking.Count > 0)
            {
                hosts = hosts.Where(taking.Contains).ToList();
            }
        }
        catch (Exception e) when (e is HttpRequestException or HomeException or TaskCanceledException or System.Text.Json.JsonException)
        {
        }

        if (!_choice.AsksWhereToApply)
        {
            return;
        }

        _hosts = hosts;
        _applyingTo.Items.Clear();
        foreach (var host in hosts)
        {
            _applyingTo.Items.Add(Countries.Name(host));
        }

        _applyingTo.SelectedIndex = -1;
        if (AppSettings.LastNationality == NationalityChoice.Other)
        {
            _applyingTo.SelectedIndex = hosts.IndexOf(AppSettings.HomeCountry);
        }
    }

    private void Apply(NationalityChoice choice)
    {
        _choice = choice;
        _applyingToField.IsVisible = choice.AsksWhereToApply;
        _login.IsEnabled = _create.IsEnabled = choice.IsComplete;
        _hint.IsVisible = !choice.IsComplete;
        _hint.Text = choice.AsksWhereToApply ? "Select the country you are applying to, to continue." : Prompt;
    }

#if DEBUG
    /// <summary>Test builds only: where the local stack is, reachable before anyone has signed in.</summary>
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
        };
        return button;
    }
#endif
}
