using Vnti.Wallet.App.Pages;

namespace Vnti.Wallet.App;

/// <summary>
/// The signed-in app, with the portal's menu (ADR-079). Until the first application is sent there is only the guided
/// application, the member countries, Your data and the settings; after it four tabs. Countries are added inside Applications
/// (ADR-096).
/// </summary>
public sealed class AppShell : Shell
{
    /// <summary>The guided application, before the first one is sent.</summary>
    public const string Flow = "//application-tab/application";
    public const string Applications = "//applications-tab/applications";
    public const string Profile = "//account/profile";
    public const string Trips = "//trips-tab/trips";
    public const string Card = "//wallet/card";

    private readonly IServiceProvider _services;

    public AppShell(IServiceProvider services, bool applied)
    {
        _services = services;
        Applied = applied;
        FlowDirection = L.Direction;
        FlyoutBehavior = FlyoutBehavior.Disabled;
        var tabs = new TabBar();
        if (applied)
        {
            tabs.Items.Add(Section(L.T("nav.applications"), "applications-tab", "tab_applications.png", Content<ApplicationsPage>(services, L.T("nav.applications"), "applications")));
            tabs.Items.Add(Section(L.T("nav.trips"), "trips-tab", "tab_trips.png", Content<TripsPage>(services, L.T("nav.trips"), "trips")));
            tabs.Items.Add(Section(L.T("app.nav.wallet"), "wallet", "tab_wallet.png",
                Content<CardPage>(services, L.T("nav.card"), "card"),
                Content<CredentialsPage>(services, L.T("app.nav.credentials"), "credentials")));
            tabs.Items.Add(Section(L.T("app.nav.account"), "account", "tab_account.png",
                Content<ProfilePage>(services, L.T("nav.profile"), "profile"),
                Content<DataPage>(services, L.T("nav.data"), "data"),
                Content<ServicesPage>(services, L.T("nav.services"), "countries"),
                Content<SettingsPage>(services, L.T("app.nav.settings"), "settings")));
        }
        else
        {
            tabs.Items.Add(Section(L.T("nav.short.application"), "application-tab", "tab_applications.png", Content<ApplicationFlowPage>(services, L.T("nav.application"), "application")));
            tabs.Items.Add(Section(L.T("nav.short.services"), "countries-tab", "tab_services.png", Content<ServicesPage>(services, L.T("nav.services"), "countries")));
            tabs.Items.Add(Section(L.T("nav.data"), "data-tab", "tab_account.png", Content<DataPage>(services, L.T("nav.data"), "data")));
            tabs.Items.Add(Section(L.T("app.nav.settings"), "settings-tab", "tab_settings.png", Content<SettingsPage>(services, L.T("app.nav.settings"), "settings")));
        }

        Items.Add(tabs);
    }

    /// <summary>Whether an application was sent, so all the pages are open.</summary>
    public bool Applied { get; }

    /// <summary>To the page that adds a country, on top of Applications, so Back leads there.</summary>
    internal async Task AddCountryAsync()
    {
        await GoToAsync(Applications);
        await Navigation.PushAsync(_services.GetRequiredService<ApplyPage>());
    }

    /// <summary>Sign out is on the profile page, and in the settings while there is no profile page yet (ADR-089). Asks first: signing in again needs the password.</summary>
    internal static async Task SignOutAsync(Page page, HomeApi api)
    {
        if (await page.DisplayAlertAsync(L.T("app.signOut.title"), L.T("app.signOut.body"), L.T("nav.signOut"), L.T("ui.cancel")))
        {
            await api.SignOutAsync();
        }
    }

    private static Tab Section(string title, string route, string icon, params ShellContent[] pages)
    {
        var tab = new Tab { Title = title, Route = route, Icon = icon };
        foreach (var page in pages)
        {
            tab.Items.Add(page);
        }

        return tab;
    }

    private static ShellContent Content<T>(IServiceProvider services, string title, string route)
        where T : Page => new() { Title = title, Route = route, ContentTemplate = new DataTemplate(services.GetRequiredService<T>) };
}
