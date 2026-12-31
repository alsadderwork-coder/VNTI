namespace Vnti.Wallet.App.Pages;

/// <summary>The language, light or dark, the country that keeps the profile, a lost phone, and sign out while there is no profile page yet.</summary>
public sealed class SettingsPage : ContentPage
{
    public SettingsPage(HomeApi api)
    {
        Title = L.T("app.nav.settings");
        var language = new Button { Text = L.Other.Name, Style = Ui.Style("SecondaryButton") };
        var applied = Shell.Current is AppShell { Applied: true };
        var country = Ui.Note(L.T("register.country", ("country", Countries.Name(AppSettings.HomeCountry))));
        List<IView> children =
        [
            Ui.Card(Ui.SectionTitle(L.T("nav.language")), Ui.Pressed(language, () => App.Root.ChangeLanguageAsync())),
            Ui.Card(Ui.Pressed(new Button { Text = L.T("shell.theme"), Style = Ui.Style("SecondaryButton") }, () =>
            {
                AppSettings.SwitchTheme();
                return Task.CompletedTask;
            })),
            applied ? Ui.Card(Ui.SectionTitle(L.T("ui.account")), country) : Ui.Card(Ui.SectionTitle(L.T("ui.account")), country, SignOut(this, api)),
            Ui.Card(Ui.SectionTitle(L.T("home.how")), Ui.Link(L.T("home.how"), () => Navigation.PushAsync(new HowItWorksPage(api)))),
            Ui.Card(Ui.Link(L.T("terms.title"), () => Ui.RunAsync(this, null, () => TermsPage.OpenAsync(this, api)))),
        ];
        if (applied)
        {
            children.Insert(3, Ui.Card(Ui.SectionTitle(L.T("applications.walletReset.title")), LostPhone(this, api)));
        }

        if (api.Vault.IsOn || api.Vault.CanUse)
        {
            children.Insert(2, Unlock(this, api.Vault));
        }

        children.Add(Ui.Note(L.T("app.version", ("version", $"{AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})"))));
        Content = Ui.Page([.. children]);
    }

    /// <summary>ADR-096: open the app with the fingerprint, face or screen lock of this phone.</summary>
    private static Border Unlock(Page page, SessionVault vault)
    {
        var toggle = new Switch { IsToggled = vault.IsOn, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center };
        SemanticProperties.SetDescription(toggle, L.T("app.unlock.turnOn"));
        var busy = false;
        toggle.Toggled += async (_, e) =>
        {
            if (busy || e.Value == vault.IsOn)
            {
                return;
            }

            busy = true;
            await Ui.RunAsync(page, toggle, async () =>
            {
                if (!e.Value)
                {
                    await vault.TurnOffAsync();
                }
                else if (App.Root.Session is { } session)
                {
                    await vault.TurnOnAsync(session);
                }
            });
            toggle.IsToggled = vault.IsOn;
            busy = false;
        };
        var row = new Grid { ColumnSpacing = 12, ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)] };
        row.Add(Ui.SectionTitle(L.T("app.unlock.turnOn")), 0, 0);
        row.Add(toggle, 1, 0);
        return Ui.Card(row, Ui.Note(L.T("app.unlock.setting")));
    }

    internal static Button SignOut(Page page, HomeApi api) =>
        Ui.Pressed(new Button { Text = L.T("nav.signOut"), Style = Ui.Style("DangerButton") }, () => AppShell.SignOutAsync(page, api));

    /// <summary>ADR-028: every destination cancels the wallet copies and sends a new offer.</summary>
    internal static VerticalStackLayout LostPhone(Page page, HomeApi api)
    {
        var reset = new Button { Text = L.T("applications.walletReset.button"), Style = Ui.Style("DangerButton") };
        reset.Clicked += async (_, _) => await Ui.RunAsync(page, reset, async () =>
        {
            if (await page.DisplayAlertAsync(L.T("applications.walletReset.title"), L.T("applications.walletReset.body"), L.T("applications.walletReset.button"), L.T("ui.cancel")))
            {
                await api.ResetWalletAsync(CancellationToken.None);
                Ui.Toast(L.T("applications.walletReset.done"));
            }
        });
        return Ui.Lines([Ui.Note(L.T("applications.walletReset.body")), reset]);
    }
}
