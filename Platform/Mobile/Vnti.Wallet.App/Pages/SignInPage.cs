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
        var register = new Button { Text = "Create an account", BackgroundColor = Colors.Transparent, TextColor = Colors.DarkBlue };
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

        Content = Ui.Page(
            Ui.Heading("Travel pre-clearance"),
            Ui.Note("One verified profile, one application per destination. Each destination decides under its own law."),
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
    }
}
