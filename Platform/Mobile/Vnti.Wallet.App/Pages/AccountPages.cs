using System.Net;

namespace Vnti.Wallet.App.Pages;

/// <summary>What the sign-in, registration and confirmation pages share.</summary>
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

    public static Entry Email(string? value = null) => new() { Text = value, Keyboard = Keyboard.Email, ReturnType = ReturnType.Next, FlowDirection = FlowDirection.LeftToRight };

    /// <summary>The choice counts from here on: the account is looked for, or made, at this country's service.</summary>
    public static void Use(NationalityChoice choice) => AppSettings.UseHome(choice.HomeCountry!);

    /// <summary>Goes on to a page, with the first screen as the only way back.</summary>
    public static async Task ReplaceAsync(INavigation navigation, Page next)
    {
        var passed = navigation.NavigationStack.Skip(1).ToList();
        await navigation.PushAsync(next);
        foreach (var page in passed)
        {
            navigation.RemovePage(page);
        }
    }
}

/// <summary>Sign in at the traveller service of the country that keeps the profile.</summary>
public sealed class LoginPage : ContentPage
{
    /// <param name="news">What just happened: the e-mail was confirmed, or the password changed.</param>
    public LoginPage(HomeApi api, NationalityChoice choice, string? address = null, string? news = null)
    {
        Title = L.T("app.first.login");
        var email = Accounts.Email(address);
        var password = new PasswordBox(ReturnType.Done);
        var emailField = FormField.Text(L.T("field.email"), email, L.Rules.Email);
        var passwordField = new FormField(L.T("field.password"), password, required: true, () => L.Rules.Filled(password.Value));
        var problem = Accounts.Problem();
        email.TextChanged += (_, _) => problem.Show(null);
        password.Entry.TextChanged += (_, _) => problem.Show(null);
        var signIn = new Button { Text = L.T("login.title") };
        signIn.Clicked += async (_, _) => await Ui.RunAsync(this, signIn, async () =>
        {
            if (!await FormField.CheckAsync(emailField, passwordField))
            {
                return;
            }

            Accounts.Use(choice);
            try
            {
                await api.SignInAsync(email.Text.Trim(), password.Value, CancellationToken.None);
            }
            catch (HomeException e) when (e.Code == "email-not-verified")
            {
                // Said only after the right password, so it tells nobody else that the account exists.
                await Navigation.PushAsync(new ConfirmEmailPage(api, choice, email.Text.Trim()));
                return;
            }
            catch (HomeException e) when (e.IsRefusal)
            {
                // One answer for every reason: it never tells whether the address has an account (BR-AUTH-03).
                problem.Show(L.T(e.Status == HttpStatusCode.TooManyRequests ? "login.tooMany" : "login.failed"));
                return;
            }

            AppSettings.LastNationality = choice.Nationality;
            await App.Root.EnterAsync();
        });
        List<IView> children = [Ui.Heading(L.T("login.title")), Ui.Note(L.T("login.lead")), Ui.Note(L.T("register.country", ("country", Countries.Name(choice.HomeCountry))))];
        if (news is not null)
        {
            children.Add(Ui.Notice(null, news, "Success"));
        }

        children.Add(Ui.Card(emailField, passwordField, problem, signIn));
        children.Add(Ui.Link(L.T("reset.forgotLink"), () => Navigation.PushAsync(new ForgotPasswordPage(api, choice, email.Text?.Trim()))));
        children.Add(Ui.Link(L.T("login.noAccount"), () => Accounts.ReplaceAsync(Navigation, new CreateAccountPage(api, choice))));
        Content = Ui.Page([.. children]);
    }
}

/// <summary>Create an account. Its only action asks for the code; signing in has its own page.</summary>
public sealed class CreateAccountPage : ContentPage
{
    public CreateAccountPage(HomeApi api, NationalityChoice choice)
    {
        Title = L.T("nav.register");
        // ADR-063: the nationality is part of the account. A member's citizen has their own country's; anyone else picks
        // it here, among the countries that are not members.
        var members = MemberDirectory.Current.Select(m => m.Nationality).ToHashSet();
        var own = choice.AsksWhereToApply ? null : MemberDirectory.Current.FirstOrDefault(m => m.Country == choice.Nationality)?.Nationality ?? Countries.Find(choice.Nationality)?.Alpha3;
        var nationality = own is null ? new ChoiceBox(Countries.World(members)) : new ChoiceBox([new Choice(own, Countries.Name(own))], own) { Locked = true };
        var name = new Entry { ReturnType = ReturnType.Next };
        var email = Accounts.Email();
        var password = new PasswordBox(ReturnType.Next);
        var confirm = new PasswordBox(ReturnType.Done);
        var nationalityField = FormField.Choice(L.T("app.nationality"), nationality, hint: L.T(own is null ? "register.nonMemberNationality" : "register.nationalityFixed"));
        var nameField = FormField.Text(L.T("field.name"), name, required: false);
        var emailField = FormField.Text(L.T("field.email"), email, L.Rules.Email);
        var passwordField = new FormField(L.T("field.password"), password, required: true, () => L.Rules.NewPassword(password.Value));
        var confirmField = new FormField(L.T("register.passwordConfirm"), confirm, required: true, () => L.Rules.Confirmation(confirm.Value, password.Value));
        password.Entry.TextChanged += (_, _) => confirmField.Changed();
        var problem = Accounts.Problem();
        var send = new Button { Text = L.T("nav.register") };
        send.Clicked += async (_, _) => await Ui.RunAsync(this, send, async () =>
        {
            problem.Show(null);
            if (!await FormField.CheckAsync(nationalityField, nameField, emailField, passwordField, confirmField))
            {
                return;
            }

            var address = email.Text.Trim();
            Accounts.Use(choice);
            try
            {
                await api.RegisterAsync(address, password.Value, name.Text?.Trim() ?? string.Empty, nationality.Value!, L.Language, CancellationToken.None);
            }
            catch (HomeException e) when (e.Status == HttpStatusCode.Conflict)
            {
                emailField.Fail(Accounts.Sentence(e.Message));
                await emailField.RevealAsync();
                return;
            }
            catch (HomeException e) when (e.IsRefusal)
            {
                problem.Show(e.Status == HttpStatusCode.TooManyRequests ? L.T("login.tooMany") : Accounts.Sentence(e.Message));
                return;
            }

            await Navigation.PushAsync(new ConfirmEmailPage(api, choice, address));
        });
        Content = Ui.Page(
            Ui.Heading(L.T("register.title")),
            Ui.Note(L.T("register.lead")),
            Ui.Note(L.T("register.country", ("country", Countries.Name(choice.HomeCountry)))),
            Ui.Card(nationalityField, nameField, emailField, passwordField, confirmField, problem, send),
            Ui.Link(L.T("register.chooseCountry"), () => Navigation.PopToRootAsync()));
    }
}

/// <summary>The code from the e-mail, then sign-in. Also reached from sign-in when the address was never confirmed.</summary>
public sealed class ConfirmEmailPage : ContentPage
{
    public ConfirmEmailPage(HomeApi api, NationalityChoice choice, string email)
    {
        Title = L.T("verify.title");
        var code = new Entry { ReturnType = ReturnType.Done, Keyboard = Keyboard.Numeric, MaxLength = 6, FlowDirection = FlowDirection.LeftToRight };
        var codeField = FormField.Text(L.T("field.code"), code, required: true);
        var confirm = new Button { Text = L.T("verify.confirm") };
        confirm.Clicked += async (_, _) => await Ui.RunAsync(this, confirm, async () =>
        {
            if (!await FormField.CheckAsync(codeField))
            {
                return;
            }

            try
            {
                await api.VerifyEmailAsync(email, code.Text.Trim(), CancellationToken.None);
            }
            catch (HomeException e) when (e.IsRefusal)
            {
                codeField.Fail(L.T(e.Status == HttpStatusCode.TooManyRequests ? "login.tooMany" : "verify.invalid"));
                return;
            }

            await Accounts.ReplaceAsync(Navigation, new LoginPage(api, choice, email, L.T("login.verified")));
        });
        Button resend = new() { Text = L.T("verify.resend"), Style = Ui.Style("SecondaryButton") };
        resend.Clicked += async (_, _) => await Ui.RunAsync(this, resend, async () =>
        {
            try
            {
                await api.ResendCodeAsync(email, CancellationToken.None);
            }
            catch (HomeException e) when (e.Status == HttpStatusCode.TooManyRequests)
            {
                codeField.Fail(L.T("login.tooMany"));
                return;
            }

            code.Text = string.Empty;
            Ui.Toast(L.T("verify.resent"));
        });
        Content = Ui.Page(
            Ui.Heading(L.T("verify.title")),
            Ui.Note(L.T("app.verify.lead", ("email", email))),
            Ui.Card(codeField, confirm, resend));
    }
}

/// <summary>ADR-063: asks for a code to choose a new password; the answer is the same whether or not the address has an account.</summary>
public sealed class ForgotPasswordPage : ContentPage
{
    public ForgotPasswordPage(HomeApi api, NationalityChoice choice, string? address)
    {
        Title = L.T("reset.forgotTitle");
        var email = Accounts.Email(address);
        var emailField = FormField.Text(L.T("field.email"), email, L.Rules.Email);
        var send = new Button { Text = L.T("reset.send") };
        send.Clicked += async (_, _) => await Ui.RunAsync(this, send, async () =>
        {
            if (!await FormField.CheckAsync(emailField))
            {
                return;
            }

            Accounts.Use(choice);
            try
            {
                await api.ForgotPasswordAsync(email.Text.Trim(), CancellationToken.None);
            }
            catch (HomeException e) when (e.Status == HttpStatusCode.TooManyRequests)
            {
                emailField.Fail(L.T("reset.tooMany"));
                return;
            }

            await Navigation.PushAsync(new ResetPasswordPage(api, choice, email.Text.Trim()));
        });
        Content = Ui.Page(Ui.Heading(L.T("reset.forgotTitle")), Ui.Note(L.T("reset.forgotLead")), Ui.Card(emailField, send));
    }
}

/// <summary>The code from the e-mail and the new password; every session of the account ends.</summary>
public sealed class ResetPasswordPage : ContentPage
{
    public ResetPasswordPage(HomeApi api, NationalityChoice choice, string email)
    {
        Title = L.T("reset.title");
        var code = new Entry { ReturnType = ReturnType.Next, MaxLength = 8, TextTransform = TextTransform.Uppercase, IsTextPredictionEnabled = false, FlowDirection = FlowDirection.LeftToRight };
        var password = new PasswordBox(ReturnType.Next);
        var repeat = new PasswordBox(ReturnType.Done);
        var codeField = FormField.Text(L.T("reset.code"), code, required: true);
        var passwordField = new FormField(L.T("reset.newPassword"), password, required: true, () => L.Rules.NewPassword(password.Value));
        var repeatField = new FormField(L.T("reset.repeat"), repeat, required: true, () => L.Rules.Confirmation(repeat.Value, password.Value));
        password.Entry.TextChanged += (_, _) => repeatField.Changed();
        var problem = Accounts.Problem();
        var save = new Button { Text = L.T("reset.submit") };
        save.Clicked += async (_, _) => await Ui.RunAsync(this, save, async () =>
        {
            problem.Show(null);
            if (!await FormField.CheckAsync(codeField, passwordField, repeatField))
            {
                return;
            }

            try
            {
                await api.ResetPasswordAsync(email, code.Text.Trim(), password.Value, CancellationToken.None);
            }
            catch (HomeException e) when (e.IsRefusal)
            {
                problem.Show(L.T(e.Status == HttpStatusCode.TooManyRequests ? "reset.tooMany" : "reset.failed"));
                return;
            }

            await Accounts.ReplaceAsync(Navigation, new LoginPage(api, choice, email, L.T("reset.done")));
        });
        Content = Ui.Page(
            Ui.Heading(L.T("reset.title")),
            Ui.Notice(null, L.T("reset.sent"), "Success"),
            Ui.Note(L.T("reset.lead")),
            Ui.Card(codeField, passwordField, repeatField, problem, save),
            Ui.Link(L.T("reset.again"), () => Navigation.PopAsync()));
    }
}
