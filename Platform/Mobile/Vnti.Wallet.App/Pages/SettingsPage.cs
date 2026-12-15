using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>The traveller's home country and its service address (ADR-031), lost-phone reset, and sign out.</summary>
public sealed class SettingsPage : ContentPage
{
    public SettingsPage(HomeApi api)
    {
        Title = "Settings";
        var home = new Picker { Title = "Home country" };
        foreach (var member in AppSettings.Members)
        {
            home.Items.Add(member.Name);
        }

        home.SelectedIndex = Math.Max(0, AppSettings.Members.ToList().FindIndex(m => m.Country == AppSettings.HomeCountry));
        var url = Ui.Field("Service address (optional)", AppSettings.HomeBaseUrl.ToString(), Keyboard.Url);
        home.SelectedIndexChanged += (_, _) => url.Text = AppSettings.Members[Math.Max(0, home.SelectedIndex)].DefaultUrl.ToString();
        var save = new Button { Text = "Save home country" };
        save.Clicked += async (_, _) =>
        {
            var member = AppSettings.Members[Math.Max(0, home.SelectedIndex)];
            var typed = url.Text?.Trim();
            if (string.IsNullOrEmpty(typed) || (Uri.TryCreate(typed, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"))
            {
                var custom = string.IsNullOrEmpty(typed) || new Uri(typed) == member.DefaultUrl ? null : new Uri(typed);
                AppSettings.SetHome(member.Country, custom);
                await api.SignOutAsync();
                await DisplayAlertAsync("Saved", "Close and reopen the app, then sign in with your account at this country's service.", "OK");
            }
            else
            {
                await DisplayAlertAsync("Not an address", "Enter a full address such as http://192.168.1.20:5101, or leave it empty.", "OK");
            }
        };
        var reset = new Button { Text = "Lost or replaced phone: cancel wallet copies", BackgroundColor = Colors.Transparent, TextColor = Colors.DarkRed };
        reset.Clicked += async (_, _) => await Ui.RunAsync(this, reset, async () =>
        {
            if (await DisplayAlertAsync("Cancel wallet copies", "Every destination cancels the wallet copies of your authorisations, on every device, and sends a new offer. Your authorisations stay valid. Add them again from Applications.", "Cancel copies", "Keep"))
            {
                await api.ResetWalletAsync(CancellationToken.None);
                await DisplayAlertAsync("Requested", "New wallet offers appear in Applications shortly.", "OK");
            }
        });
        var signOut = new Button { Text = "Sign out", BackgroundColor = Colors.Transparent, TextColor = Colors.DarkRed };
        signOut.Clicked += async (_, _) => await api.SignOutAsync();
        Content = Ui.Page(
            Ui.Note("Your account is with your own country's traveller service. If your country is not a member, choose the member country you visited last."),
            home,
            Ui.Note("Development: the Android emulator reaches the computer running the pilot at 10.0.2.2; a phone needs the computer's address on the same network (see the hand-over notes)."),
            url,
            save,
            reset,
            signOut,
            Ui.Note($"App {AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})"));
    }
}
