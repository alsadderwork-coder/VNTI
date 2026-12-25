using Vnti.Mrtd;
using Vnti.Wallet.App.Services;
using Vnti.Wallet.Core.Forms;

namespace Vnti.Wallet.App.Pages;

/// <summary>Adds a passport. The data page can be scanned (MRZ text recognition) to fill the fields; the traveller checks them.</summary>
public sealed class AddPassportPage : ContentPage
{
    public AddPassportPage(HomeApi home, IMrzScanner scanner, PersonalDetails? personal)
    {
        Title = "Add passport";
        var country = new Entry { Text = personal?.Nationality, MaxLength = 3, Placeholder = "JOR" };
        var number = new Entry();
        var expiry = new DatePicker { Date = DateTime.Today.AddYears(5), MinimumDate = DateTime.Today };
        FormField[] fields =
        [
            FormField.Text("Issuing country", country, v => FieldRules.CountryCode(v, "Enter the issuing country."), hint: "The 3 letters printed in the passport."),
            FormField.Text("Passport number", number, v => FieldRules.Required(v, "Enter the passport number.")),
            new FormField("Date of expiry", expiry, required: true, () => expiry.Date is null ? "Select the date of expiry." : null),
        ];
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

            // German passports print the single letter D; the home service holds DEU.
            country.Text = mrz.IssuingState.Replace("<", string.Empty, StringComparison.Ordinal) is { Length: 3 } code ? code : mrz.IssuingState.StartsWith('D') ? "DEU" : string.Empty;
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
            if (!await FormField.CheckAsync(fields))
            {
                return;
            }

            var expiresOn = DateOnly.FromDateTime(expiry.Date ?? DateTime.Today);
            await home.AddPassportAsync(country.Text?.Trim().ToUpperInvariant() ?? string.Empty, number.Text?.Trim().ToUpperInvariant() ?? string.Empty, expiresOn, CancellationToken.None);
            ChipPortrait.Forget();
            await ChipKeys.RememberAsync(number.Text!.Trim().ToUpperInvariant(), expiresOn);
            await Navigation.PopAsync();
        });
        Content = Ui.Page([Ui.Note("Use the passport you will travel with. The data page is read on this phone; the picture is not sent."), scan, pick, .. fields, save]);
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
