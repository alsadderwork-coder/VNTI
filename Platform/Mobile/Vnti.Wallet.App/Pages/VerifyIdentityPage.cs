using Vnti.Mrtd;
using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// Identity verification from the phone (ADR-027): 1. read the passport chip over NFC with the MRZ key;
/// 2. take a selfie with the KYC provider's capture (the simulator in the pilot); 3. send EF.SOD and DG1 with
/// the capture reference. The Home runs Passive Authentication; the chip photo (DG2) is only shown here.
/// </summary>
public sealed class VerifyIdentityPage : ContentPage
{
    private ChipReadResult? _chip;
    private string? _face;

    public VerifyIdentityPage(HomeApi home, IPassportChipReader reader, PersonalDetails personal)
    {
        Title = "Verify identity";
        var number = Ui.Field("Passport number");
        var birth = new DatePicker { Date = personal.DateOfBirth.ToDateTime(TimeOnly.MinValue) };
        var expiry = new DatePicker { Date = DateTime.Today.AddYears(5) };
        var chipStatus = Ui.Note(reader.Unavailable ?? "Hold the passport closed, flat against the back of the phone, after you tap Read chip.");
        var photo = new Image { HeightRequest = 160, IsVisible = false, Aspect = Aspect.AspectFit };
        var read = new Button { Text = "Read chip", IsEnabled = reader.Unavailable is null };
        var scenario = new Picker { Title = "Simulator scenario", ItemsSource = SimulatedKycCapture.Scenarios, SelectedIndex = 0 };
#if !DEBUG
        scenario.IsVisible = false;
#endif
        var selfie = new Button { Text = "Take selfie" };
        var faceStatus = Ui.Note("The selfie is compared with your passport by the identity provider.");
        var submit = new Button { Text = "Submit for verification" };

        Loaded += async (_, _) =>
        {
            if (await ChipKeys.RecallAsync() is { } remembered)
            {
                number.Text = remembered.Number;
                expiry.Date = remembered.Expiry.ToDateTime(TimeOnly.MinValue);
            }
        };

        read.Clicked += async (_, _) => await Ui.RunAsync(this, read, async () =>
        {
            var key = ChipKeys.For(number.Text?.Trim().ToUpperInvariant() ?? string.Empty, DateOnly.FromDateTime(birth.Date ?? DateTime.Today), DateOnly.FromDateTime(expiry.Date ?? DateTime.Today));
            chipStatus.Text = "Waiting for the passport…";
            var progress = new Progress<ChipReadProgress>(p => chipStatus.Text = p.BytesTotal > 0 ? $"Reading {p.Step}: {p.BytesRead * 100 / p.BytesTotal}%" : "Opening the chip…");
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try
            {
                _chip = await reader.ReadAsync(key, progress, timeout.Token);
            }
            catch
            {
                chipStatus.Text = "Not read. Check the number and dates, then hold the passport still against the phone.";
                throw;
            }

            chipStatus.Text = $"Chip read ({_chip.Protocol}, {_chip.Cipher}): {_chip.Mrz?.GivenNames} {_chip.Mrz?.Surname}";
            if (_chip.Dg2 is { } dg2 && Lds.Dg2Face(dg2) is { MediaType: "image/jpeg" } face)
            {
                photo.Source = ImageSource.FromStream(() => new MemoryStream(face.Image));
                photo.IsVisible = true;
            }
        });

        selfie.Clicked += async (_, _) => await Ui.RunAsync(this, selfie, async () =>
        {
            _face = await SimulatedKycCapture.CaptureFaceAsync(scenario.SelectedItem as string ?? "genuine");
            faceStatus.Text = _face is null ? "No selfie taken." : "Selfie captured.";
        });

        submit.Clicked += async (_, _) => await Ui.RunAsync(this, submit, async () =>
        {
            if (_face is null)
            {
                await DisplayAlertAsync("Selfie needed", "Take a selfie first.", "OK");
                return;
            }

            if (_chip is null && reader.Unavailable is null
                && !await DisplayAlertAsync("Chip not read", "Without the chip, the passport is checked by the identity provider only. Continue?", "Continue", "Read chip"))
            {
                return;
            }

            var chip = _chip is null ? null : new ChipDataInput(Convert.ToBase64String(_chip.Sod), new Dictionary<int, string> { [1] = Convert.ToBase64String(_chip.Dg1) });
            var profile = await home.VerifyIdentityAsync(_face, chip, CancellationToken.None);
            var document = profile.Documents is { Count: > 0 } documents ? documents[^1] : null;
            await DisplayAlertAsync("Verification finished", $"Profile: {profile.Status}. Chip: {document?.ChipStatus ?? "none"}.", "OK");
            await Navigation.PopAsync();
        });

        Content = Ui.Page(
            Ui.Heading("1. Passport chip"),
            number,
            new Label { Text = "Date of birth" },
            birth,
            new Label { Text = "Date of expiry" },
            expiry,
            read,
            chipStatus,
            photo,
            Ui.Heading("2. Selfie"),
            scenario,
            selfie,
            faceStatus,
            Ui.Heading("3. Submit"),
            Ui.Note("Sent to VNTI: the chip's security object and data group 1 (the printed data), and the provider's capture reference. The chip photo stays on this phone."),
            submit);
    }
}
