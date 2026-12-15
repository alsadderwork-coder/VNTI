using Vnti.Wallet.App.Pages;

namespace Vnti.Wallet.App;

/// <summary>The signed-in app: profile, apply, applications, trips, card, wallet and settings tabs.</summary>
public sealed class AppShell : Shell
{
    public AppShell(IServiceProvider services)
    {
        var tabs = new TabBar();
        tabs.Items.Add(Tab<ProfilePage>(services, "Profile", "profile"));
        tabs.Items.Add(Tab<ApplyPage>(services, "Apply", "apply"));
        tabs.Items.Add(Tab<ApplicationsPage>(services, "Applications", "applications"));
        tabs.Items.Add(Tab<TripsPage>(services, "Trips", "trips"));
        tabs.Items.Add(Tab<CardPage>(services, "Card", "card"));
        tabs.Items.Add(Tab<CredentialsPage>(services, "Wallet", "credentials"));
        tabs.Items.Add(Tab<SettingsPage>(services, "Settings", "settings"));
        Items.Add(tabs);
    }

    private static ShellContent Tab<T>(IServiceProvider services, string title, string route)
        where T : Page => new() { Title = title, Route = route, ContentTemplate = new DataTemplate(services.GetRequiredService<T>) };
}
