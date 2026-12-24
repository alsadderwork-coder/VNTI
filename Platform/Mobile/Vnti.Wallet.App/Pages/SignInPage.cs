using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>Choose your nationality (ADR-051), then sign in or create an account at the traveller service of the country that keeps your profile.</summary>
public sealed class SignInPage : ContentPage
{
    public SignInPage(HomeApi api, Action signedIn)
    {
        Title = "VNTI";

        // ADR-051 decision 1: nationality first. A member's citizen keeps the profile with their own country; anyone
        // else chooses the member country they are applying to, among those that take citizens of other countries.
        var nationality = new Picker { Title = "Choose your nationality" };
        foreach (var member in AppSettings.Members)
        {
            nationality.Items.Add(Countries.Name(member.Country));
        }

        nationality.Items.Add("Another country");
        var applyingTo = new Picker { Title = "Country you are applying to", IsVisible = false };
        var hostNote = Ui.Note("This country checks your identity, keeps your profile, is part of every application you make and decides first.");
        hostNote.IsVisible = false;
        List<(string Country, string Name, Uri DefaultUrl)> hosts = [.. AppSettings.Members];
        var server = Ui.Note($"Server: {HomeApi.BaseUrl}");
        var current = AppSettings.Members.ToList().FindIndex(m => m.Country == AppSettings.HomeCountry);
        nationality.SelectedIndex = Math.Max(0, current);

        void Choose(string country)
        {
            AppSettings.SetHome(country, null);
            server.Text = $"Server: {HomeApi.BaseUrl}";
        }

        nationality.SelectedIndexChanged += async (_, _) =>
        {
            var other = nationality.SelectedIndex == AppSettings.Members.Count;
            applyingTo.IsVisible = hostNote.IsVisible = other;
            if (!other)
            {
                Choose(AppSettings.Members[Math.Max(0, nationality.SelectedIndex)].Country);
                return;
            }

            // The member list as a home publishes it says which members take citizens of other countries. Without an
            // answer every member is offered, and a member that does not take them refuses at sign-up.
            try
            {
                var profiles = await api.CountryProfilesAsync(CancellationToken.None);
                var taking = profiles.Where(p => p.Participation == "full" && p.AcceptsNonMemberNationals != false).Select(p => p.Country).ToHashSet();
                if (taking.Count > 0)
                {
                    hosts = AppSettings.Members.Where(m => taking.Contains(m.Country)).ToList();
                }
            }
            catch (Exception)
            {
                hosts = [.. AppSettings.Members];
            }

            applyingTo.Items.Clear();
            foreach (var host in hosts)
            {
                applyingTo.Items.Add(Countries.Name(host.Country));
            }

            applyingTo.SelectedIndex = hosts.Count > 0 ? 0 : -1;
        };
        applyingTo.SelectedIndexChanged += (_, _) =>
        {
            if (applyingTo.SelectedIndex >= 0 && applyingTo.SelectedIndex < hosts.Count)
            {
                Choose(hosts[applyingTo.SelectedIndex].Country);
            }
        };
        var email = Ui.Field("E-mail", keyboard: Keyboard.Email);
        var password = new Entry { Placeholder = "Password", IsPassword = true };
        var confirm = new Entry { Placeholder = "Confirm password", IsPassword = true, IsVisible = false };
        var name = Ui.Field("Your name (for e-mails)");
        var code = Ui.Field("Code from the e-mail", keyboard: Keyboard.Text);
        name.IsVisible = false;
        code.IsVisible = false;
        var signIn = new Button { Text = "Sign in" };
        var register = new Button { Text = "Create an account", Style = Ui.Style("SecondaryButton") };
        var verify = new Button { Text = "Confirm e-mail and sign in", IsVisible = false };

        signIn.Clicked += async (_, _) => await Ui.RunAsync(this, signIn, async () =>
        {
            await api.SignInAsync(email.Text?.Trim() ?? string.Empty, password.Text ?? string.Empty, CancellationToken.None);
            signedIn();
        });
        register.Clicked += async (_, _) =>
        {
            if (!name.IsVisible)
            {
                name.IsVisible = confirm.IsVisible = true;
                register.Text = "Send me a code";
                return;
            }

            if (!string.Equals(password.Text, confirm.Text, StringComparison.Ordinal))
            {
                await DisplayAlertAsync("Create an account", "The two passwords are not the same.", "OK");
                return;
            }

            await Ui.RunAsync(this, register, async () =>
            {
                await api.RegisterAsync(email.Text?.Trim() ?? string.Empty, password.Text ?? string.Empty, name.Text?.Trim() ?? string.Empty, CancellationToken.None);
                code.IsVisible = verify.IsVisible = true;
                register.IsVisible = signIn.IsVisible = confirm.IsVisible = false;
            });
        };
        verify.Clicked += async (_, _) => await Ui.RunAsync(this, verify, async () =>
        {
            await api.VerifyEmailAsync(email.Text?.Trim() ?? string.Empty, code.Text?.Trim() ?? string.Empty, CancellationToken.None);
            await api.SignInAsync(email.Text?.Trim() ?? string.Empty, password.Text ?? string.Empty, CancellationToken.None);
            signedIn();
        });

        // Brand header over the hero background; the form sits on a card that rises over it.
        var header = new VerticalStackLayout
        {
            Spacing = 10,
            Padding = new Thickness(24, 56, 24, 72),
            Children =
            {
                new Image { Source = "vnti_mark.png", HeightRequest = 64, WidthRequest = 64, HorizontalOptions = LayoutOptions.Start },
                new Label { Text = "Travel pre-clearance", FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                new Label { Text = "One verified profile and one application. Each member country decides under its own law.", FontSize = 15, TextColor = Colors.White.WithAlpha(0.9f) },
            },
        };
        var form = Ui.Card(
            Ui.SectionTitle("Sign in"),
            Ui.Note("Your profile is kept by one member country: your own if it is a member, otherwise the member country you are applying to."),
            nationality,
            applyingTo,
            hostNote,
            email,
            password,
            confirm,
            name,
            code,
            signIn,
            verify,
            register,
            server);
        form.Margin = new Thickness(16, -48, 16, 24);

        var hero = new Grid { HeightRequest = 320 };
        hero.Add(new Image { Source = "hero_background.png", Aspect = Aspect.AspectFill });
        hero.Add(header);
        Content = new ScrollView { Content = new VerticalStackLayout { Children = { hero, form } } };
        NavigationPage.SetHasNavigationBar(this, false);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (Content is ScrollView { Content: VerticalStackLayout stack } && stack.Children.Count > 1 && stack.Children[1] is VisualElement form)
        {
            await Ui.EnterAsync(form);
        }
    }
}
