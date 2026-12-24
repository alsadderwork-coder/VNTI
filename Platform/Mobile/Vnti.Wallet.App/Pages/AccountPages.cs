using Vnti.Wallet.App.Services;
using Vnti.Wallet.Core.Forms;

namespace Vnti.Wallet.App.Pages;

/// <summary>What the login, registration and confirmation pages share.</summary>
internal static class Accounts
{
    public static Label Problem() => new Label { FontSize = 14, IsVisible = false }.Themed(Label.TextColorProperty, "Danger");

    public static void Show(this Label problem, string? message)
    {
        problem.Text = message;
        problem.IsVisible = !string.IsNullOrEmpty(message);
        if (problem.IsVisible)
        {
            SemanticScreenReader.Announce(message!);
        }
    }

    public static string Sentence(string message) => message.Length == 0 ? message : $"{char.ToUpperInvariant(message[0])}{message[1..].TrimEnd('.')}.";

    /// <summary>The choice counts from here on: the account is looked for, or made, at this country's service.</summary>
    public static void Use(NationalityChoice choice) => AppSettings.UseHome(choice.HomeCountry!);

    public static async Task SignInAsync(HomeApi api, NationalityChoice choice, string email, string password, Action signedIn)
    {
        Use(choice);
        await api.SignInAsync(email, password, CancellationToken.None);
        AppSettings.LastNationality = choice.Nationality;
        signedIn();
    }
}

/// <summary>Sign in at the traveller service of the country that keeps the profile.</summary>
public sealed class LoginPage : ContentPage
{
    public LoginPage(HomeApi api, NationalityChoice choice, Action signedIn)
    {
        Title = "Login";
        var email = new Entry { Keyboard = Keyboard.Email, ReturnType = ReturnType.Next };
        var password = new Entry { IsPassword = true, ReturnType = ReturnType.Done };
        var emailField = FormField.Text("E-mail", email, FieldRules.Email);
        var passwordField = FormField.Text("Password", password, v => FieldRules.Required(v, "Enter your password."));
        var problem = Accounts.Problem();
        email.TextChanged += (_, _) => problem.Show(null);
        password.TextChanged += (_, _) => problem.Show(null);
        var signIn = new Button { Text = "Sign in" };
        signIn.Clicked += async (_, _) => await Ui.RunAsync(this, signIn, async () =>
        {
            if (!await FormField.CheckAsync(emailField, passwordField))
            {
                return;
            }

            var (address, secret) = (email.Text.Trim(), password.Text);
            try
            {
                await Accounts.SignInAsync(api, choice, address, secret, signedIn);
            }
            catch (HomeException e) when (e.Message.Contains("not verified", StringComparison.OrdinalIgnoreCase))
            {
                await Navigation.PushAsync(new ConfirmEmailPage(api, choice, address, secret, signedIn));
            }
            catch (HomeException e) when (e.Status < System.Net.HttpStatusCode.InternalServerError)
            {
                problem.Show(Accounts.Sentence(e.Message));
            }
        });
        Content = Ui.Page(
            Ui.Heading("Welcome back"),
            Ui.Note($"Your profile is kept by {Countries.Name(choice.HomeCountry!)}."),
            Ui.Card(emailField, passwordField, problem, signIn));
    }
}

/// <summary>Create an account. The only action is asking for the code; signing in has its own page.</summary>
public sealed class CreateAccountPage : ContentPage
{
    public CreateAccountPage(HomeApi api, NationalityChoice choice, Action signedIn)
    {
        Title = "Create account";
        var name = new Entry { ReturnType = ReturnType.Next };
        var email = new Entry { Keyboard = Keyboard.Email, ReturnType = ReturnType.Next };
        var password = new Entry { IsPassword = true, ReturnType = ReturnType.Next };
        var confirm = new Entry { IsPassword = true, ReturnType = ReturnType.Done };
        var nameField = FormField.Text("Your name", name, v => FieldRules.Required(v, "Enter your name."), hint: "Used in the e-mails we send you.");
        var emailField = FormField.Text("E-mail", email, FieldRules.Email);
        var passwordField = FormField.Text("Password", password, FieldRules.NewPassword, hint: $"At least {FieldRules.MinimumPasswordLength} characters.");
        var confirmField = FormField.Text("Confirm password", confirm, v => FieldRules.Confirmation(v, password.Text));
        password.TextChanged += (_, _) => confirmField.Changed();
        var problem = Accounts.Problem();
        var send = new Button { Text = "Send me a code" };
        send.Clicked += async (_, _) => await Ui.RunAsync(this, send, async () =>
        {
            problem.Show(null);
            if (!await FormField.CheckAsync(nameField, emailField, passwordField, confirmField))
            {
                return;
            }

            var (address, secret) = (email.Text.Trim(), password.Text);
            Accounts.Use(choice);
            try
            {
                await api.RegisterAsync(address, secret, name.Text.Trim(), CancellationToken.None);
            }
            catch (HomeException e) when (e.Status == System.Net.HttpStatusCode.Conflict)
            {
                emailField.Fail(Accounts.Sentence(e.Message));
                await emailField.RevealAsync();
                return;
            }
            catch (HomeException e) when (e.Status < System.Net.HttpStatusCode.InternalServerError)
            {
                problem.Show(Accounts.Sentence(e.Message));
                return;
            }

            await Navigation.PushAsync(new ConfirmEmailPage(api, choice, address, secret, signedIn));
        });
        Content = Ui.Page(
            Ui.Heading("Create your account"),
            Ui.Note($"Your profile will be kept by {Countries.Name(choice.HomeCountry!)}. We send a code to your e-mail address to confirm it is yours."),
            Ui.Card(nameField, emailField, passwordField, confirmField, problem, send));
    }
}

/// <summary>The code from the e-mail, then straight into the app. Also reached from Login when the address was never confirmed.</summary>
public sealed class ConfirmEmailPage : ContentPage
{
    public ConfirmEmailPage(HomeApi api, NationalityChoice choice, string email, string password, Action signedIn)
    {
        Title = "Confirm your e-mail";
        var code = new Entry { ReturnType = ReturnType.Done };
        var codeField = FormField.Text("Code from the e-mail", code, v => FieldRules.Required(v, "Enter the code from the e-mail."));
        var confirm = new Button { Text = "Confirm and continue" };
        var verified = false;
        confirm.Clicked += async (_, _) => await Ui.RunAsync(this, confirm, async () =>
        {
            if (!await FormField.CheckAsync(codeField))
            {
                return;
            }

            try
            {
                // The code works once: when only the sign-in after it failed, do not send it again.
                if (!verified)
                {
                    await api.VerifyEmailAsync(email, code.Text.Trim(), CancellationToken.None);
                    verified = true;
                }

                await Accounts.SignInAsync(api, choice, email, password, signedIn);
            }
            catch (HomeException e) when (e.Status < System.Net.HttpStatusCode.InternalServerError)
            {
                codeField.Fail(Accounts.Sentence(e.Message));
            }
        });
        Content = Ui.Page(
            Ui.Heading("Check your e-mail"),
            Ui.Note($"We sent a code to {email}. Enter it here to finish."),
            Ui.Card(codeField, confirm));
    }
}
