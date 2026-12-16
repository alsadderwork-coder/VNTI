using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>Choose the home country, then sign in or create an account at its traveller service (ADR-031).</summary>
public sealed class SignInPage : ContentPage
{
    public SignInPage(HomeApi api, Action signedIn)
    {
        Title = "VNTI";
        var home = new Picker { Title = "Home country" };
        foreach (var member in AppSettings.Members)
        {
            home.Items.Add(member.Name);
        }

        home.SelectedIndex = Math.Max(0, AppSettings.Members.ToList().FindIndex(m => m.Country == AppSettings.HomeCountry));
        var server = Ui.Note($"Server: {HomeApi.BaseUrl}");
        home.SelectedIndexChanged += (_, _) =>
        {
            AppSettings.SetHome(AppSettings.Members[Math.Max(0, home.SelectedIndex)].Country, null);
            server.Text = $"Server: {HomeApi.BaseUrl}";
        };
        var email = Ui.Field("E-mail", keyboard: Keyboard.Email);
        var password = new Entry { Placeholder = "Password", IsPassword = true };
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
                name.IsVisible = true;
                register.Text = "Send me a code";
                return;
            }

            await Ui.RunAsync(this, register, async () =>
            {
                await api.RegisterAsync(email.Text?.Trim() ?? string.Empty, password.Text ?? string.Empty, name.Text?.Trim() ?? string.Empty, CancellationToken.None);
                code.IsVisible = verify.IsVisible = true;
                register.IsVisible = signIn.IsVisible = false;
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
                new Label { Text = "One verified profile, one application per destination. Each destination decides under its own law.", FontSize = 15, TextColor = Colors.White.WithAlpha(0.9f) },
            },
        };
        var form = Ui.Card(
            Ui.SectionTitle("Sign in"),
            Ui.Note("Your account is with your own country's traveller service. If your country is not a member, choose the member country you visited last."),
            home,
            email,
            password,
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
