using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>Sign in, or create an account and confirm the e-mail address with the code the Hub sends.</summary>
public sealed class SignInPage : ContentPage
{
    public SignInPage(HubApi hub, Action signedIn)
    {
        Title = "VNTI";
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
            await hub.SignInAsync(email.Text?.Trim() ?? string.Empty, password.Text ?? string.Empty, CancellationToken.None);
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
                await hub.RegisterAsync(email.Text?.Trim() ?? string.Empty, password.Text ?? string.Empty, name.Text?.Trim() ?? string.Empty, CancellationToken.None);
                code.IsVisible = verify.IsVisible = true;
                register.IsVisible = signIn.IsVisible = false;
            });
        };
        verify.Clicked += async (_, _) => await Ui.RunAsync(this, verify, async () =>
        {
            await hub.VerifyEmailAsync(email.Text?.Trim() ?? string.Empty, code.Text?.Trim() ?? string.Empty, CancellationToken.None);
            await hub.SignInAsync(email.Text?.Trim() ?? string.Empty, password.Text ?? string.Empty, CancellationToken.None);
            signedIn();
        });

        Content = Ui.Page(
            Ui.Heading("Travel pre-clearance"),
            Ui.Note("One verified profile, one application per destination. Each destination decides under its own law."),
            email,
            password,
            name,
            code,
            signIn,
            verify,
            register,
            Ui.Note($"Server: {HubApi.BaseUrl}"));
    }
}
