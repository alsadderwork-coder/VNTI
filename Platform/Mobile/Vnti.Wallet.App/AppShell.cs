using Vnti.Wallet.App.Pages;

namespace Vnti.Wallet.App;

/// <summary>
/// The signed-in app. Five bottom tabs, the most Android's bottom navigation shows without a "More" overflow:
/// Services (browse and apply), Applications, Trips, Wallet (card and credentials as top tabs) and Account
/// (profile and settings as top tabs).
/// </summary>
public sealed class AppShell : Shell
{
    public AppShell(IServiceProvider services)
    {
        var tabs = new TabBar();
        tabs.Items.Add(Section("Services", "services", "tab_services.png", Content<ApplyPage>(services, "Services", "apply")));
        tabs.Items.Add(Section("Applications", "applications-tab", "tab_applications.png", Content<ApplicationsPage>(services, "Applications", "applications")));
        tabs.Items.Add(Section("Trips", "trips-tab", "tab_trips.png", Content<TripsPage>(services, "Trips", "trips")));
        tabs.Items.Add(Section("Wallet", "wallet", "tab_wallet.png", Content<CardPage>(services, "Card", "card"), Content<CredentialsPage>(services, "Credentials", "credentials")));
        tabs.Items.Add(Section("Account", "account", "tab_account.png", Content<ProfilePage>(services, "Profile", "profile"), Content<SettingsPage>(services, "Settings", "settings")));
        Items.Add(tabs);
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
