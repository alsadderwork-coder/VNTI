using Vnti.Wallet.App.Pages;

namespace Vnti.Wallet.App;

public sealed class AppShell : Shell
{
    public AppShell(IServiceProvider services)
    {
        Items.Add(new ShellContent
        {
            Title = "Authorisations",
            Route = "credentials",
            ContentTemplate = new DataTemplate(services.GetRequiredService<CredentialsPage>),
        });
    }
}
