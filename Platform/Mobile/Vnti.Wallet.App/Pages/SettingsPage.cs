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
        var url = Ui.Field("https://", AppSettings.HomeBaseUrl.ToString(), Keyboard.Url);
        var address = FormField.Text("Service address", url, v => string.IsNullOrWhiteSpace(v) || (Uri.TryCreate(v.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https") ? null : "Enter a full address such as http://192.168.1.20:5101, or leave it empty.", required: false);
        home.SelectedIndexChanged += (_, _) => url.Text = AppSettings.Members[Math.Max(0, home.SelectedIndex)].DefaultUrl.ToString();
        var save = new Button { Text = "Save home country" };
        save.Clicked += async (_, _) => await Ui.RunAsync(this, save, async () =>
        {
            if (!await FormField.CheckAsync(address))
            {
                return;
            }

            var member = AppSettings.Members[Math.Max(0, home.SelectedIndex)];
            var typed = url.Text?.Trim();
            var custom = string.IsNullOrEmpty(typed) || new Uri(typed) == member.DefaultUrl ? null : new Uri(typed);
            if (!await DisplayAlertAsync("Save and sign out", "You are signed out, then sign in with your account at this country's service.", "Continue", "Cancel"))
            {
                return;
            }

            if (member.Country != AppSettings.HomeCountry)
            {
                // The first screen's earlier choice belonged to the earlier country.
                AppSettings.LastNationality = null;
            }

            // Sign out where the session is, before the address changes. Signing out shows the first screen.
            await api.SignOutAsync();
            AppSettings.SetHome(member.Country, custom);
        });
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
            address,
            save,
            reset,
            signOut,
            Ui.Note($"App {AppInfo.Current.VersionString} ({AppInfo.Current.BuildString})"));
    }
}
