using Vnti.Mrtd;
using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>Adds a passport. The data page can be scanned (MRZ text recognition) to fill the fields; the traveller checks them.</summary>
public sealed class AddPassportPage : ContentPage
{
    public AddPassportPage(HomeApi home, IMrzScanner scanner, PersonalDetails? personal)
    {
        Title = "Add passport";
        var country = Ui.Field("Issuing country (3 letters, e.g. JOR)", personal?.Nationality);
        var number = Ui.Field("Passport number");
        var expiry = new DatePicker { Date = DateTime.Today.AddYears(5), MinimumDate = DateTime.Today };
        var scan = new Button { Text = "Scan the data page", IsVisible = scanner.IsAvailable };
        var pick = new Button { Text = "Use a picture of the data page", IsVisible = scanner.IsAvailable };
        scan.Clicked += async (_, _) => await Ui.RunAsync(this, scan, () => FillAsync(fromGallery: false));
        pick.Clicked += async (_, _) => await Ui.RunAsync(this, pick, () => FillAsync(fromGallery: true));

        async Task FillAsync(bool fromGallery)
        {
            if ((await scanner.ScanAsync(fromGallery, CancellationToken.None))?.Data is not { } mrz)
            {
                await DisplayAlertAsync("Not read", "The machine readable zone was not found. Take the photo flat, in good light, with both lines of characters at the bottom of the page visible, or type the details.", "OK");
                return;
            }

            country.Text = mrz.IssuingState.Replace("<", string.Empty, StringComparison.Ordinal);
            number.Text = mrz.DocumentNumber;
            expiry.Date = mrz.DateOfExpiry.ToDateTime(TimeOnly.MinValue);
            if (personal is not null && personal.DateOfBirth != mrz.DateOfBirth)
            {
                await DisplayAlertAsync("Check your details", "The date of birth in the passport differs from your profile.", "OK");
            }
        }

        var save = new Button { Text = "Add passport" };
        save.Clicked += async (_, _) => await Ui.RunAsync(this, save, async () =>
        {
            var expiresOn = DateOnly.FromDateTime(expiry.Date ?? DateTime.Today);
            await home.AddPassportAsync(country.Text?.Trim().ToUpperInvariant() ?? string.Empty, number.Text?.Trim().ToUpperInvariant() ?? string.Empty, expiresOn, CancellationToken.None);
            ChipPortrait.Forget();
            await ChipKeys.RememberAsync(number.Text!.Trim().ToUpperInvariant(), expiresOn);
            await Navigation.PopAsync();
        });
        Content = Ui.Page(Ui.Note("Use the passport you will travel with. The data page is read on this phone; the picture is not sent."), scan, pick, country, number, new Label { Text = "Date of expiry" }, expiry, save);
    }
}

/// <summary>
/// The Home returns passport numbers masked, so the app keeps the number and expiry it was given, in
/// SecureStorage, to open the chip (the MRZ key) without asking again.
/// </summary>
internal static class ChipKeys
{
    private const string Key = "vnti.chip-key";

    public static Task RememberAsync(string number, DateOnly expiry) => SecureStorage.Default.SetAsync(Key, $"{number}|{expiry:yyyy-MM-dd}");

    public static async Task<(string Number, DateOnly Expiry)?> RecallAsync()
    {
        var value = await SecureStorage.Default.GetAsync(Key);
        var parts = value?.Split('|');
        return parts is [var n, var e] && DateOnly.TryParseExact(e, "yyyy-MM-dd", out var d) ? (n, d) : null;
    }

    public static MrzKey For(string number, DateOnly birth, DateOnly expiry) => new(number, birth, expiry);
}
