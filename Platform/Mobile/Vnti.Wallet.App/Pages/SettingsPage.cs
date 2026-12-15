using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>Where the app finds VNTI (the local pilot stack in development), and sign out.</summary>
public sealed class SettingsPage : ContentPage
{
    public SettingsPage(HubApi hub)
    {
        Title = "Settings";
        var url = Ui.Field("Hub address", AppSettings.HubBaseUrl.ToString(), Keyboard.Url);
        var save = new Button { Text = "Save address" };
        save.Clicked += async (_, _) =>
        {
            if (Uri.TryCreate(url.Text?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            {
                AppSettings.SetHubBaseUrl(uri);
                await DisplayAlertAsync("Saved", "Close and reopen the app to use the new address.", "OK");
            }
            else
            {
                await DisplayAlertAsync("Not an address", "Enter a full address such as http://192.168.1.20:5100.", "OK");
            }
        };
        var reset = new Button { Text = "Lost or replaced phone: cancel wallet copies", BackgroundColor = Colors.Transparent, TextColor = Colors.DarkRed };
        reset.Clicked += async (_, _) => await Ui.RunAsync(this, reset, async () =>
        {
            if (await DisplayAlertAsync("Cancel wallet copies", "Every destination cancels the wallet copies of your authorisations, on every device, and sends a new offer. Your authorisations stay valid. Add them again from Applications.", "Cancel copies", "Keep"))
            {
                await hub.ResetWalletAsync(CancellationToken.None);
                await DisplayAlertAsync("Requested", "New wallet offers appear in Applications shortly.", "OK");
            }
        });
        var signOut = new Button { Text = "Sign out", BackgroundColor = Colors.Transparent, TextColor = Colors.DarkRed };
        signOut.Clicked += async (_, _) => await hub.SignOutAsync();
        Content = Ui.Page(
            Ui.Note("Development: the Android emulator reaches the computer running the pilot at 10.0.2.2; a phone needs the computer's address on the same network (see the hand-over notes)."),
            url,
            save,
            reset,
            signOut,
            Ui.Note($"App {AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})"));
    }
}
