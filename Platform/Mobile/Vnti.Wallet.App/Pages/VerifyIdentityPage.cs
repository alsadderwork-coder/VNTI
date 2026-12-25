using Vnti.Mrtd;
using Vnti.Wallet.App.Services;
using Vnti.Wallet.Core.Forms;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// Identity verification from the phone (ADR-027): 1. read the passport chip over NFC with the MRZ key;
/// 2. pass the live face check of the home country's identity provider (ADR-075, a real provider SDK, no simulation);
/// 3. send EF.SOD, DG1 and DG2 with the capture reference. The home service runs Passive Authentication, then has the
/// provider compare the live face with the chip photo. The home service does not keep the photo; this phone does.
/// </summary>
public sealed class VerifyIdentityPage : ContentPage
{
    private ChipReadOutcome? _chip;
    private string? _face;

    public VerifyIdentityPage(HomeApi home, IPassportChipReader reader, IIdentityCapture capture, PersonalDetails personal)
    {
        Title = "Verify identity";
        var number = new Entry();
        var birth = new DatePicker { Date = personal.DateOfBirth.ToDateTime(TimeOnly.MinValue) };
        var expiry = new DatePicker { Date = DateTime.Today.AddYears(5) };
        FormField[] fields =
        [
            FormField.Text("Passport number", number, v => FieldRules.Required(v, "Enter the passport number.")),
            new FormField("Date of birth", birth, required: true, () => birth.Date is null ? "Select your date of birth." : null),
            new FormField("Date of expiry", expiry, required: true, () => expiry.Date is null ? "Select the date of expiry." : null),
        ];
        var chipStatus = Ui.Note(reader.Unavailable ?? "Hold the passport closed, flat against the back of the phone, after you tap Read chip.");
        var photo = new Image { HeightRequest = 160, IsVisible = false, Aspect = Aspect.AspectFit };
        var read = new Button { Text = "Read chip", IsEnabled = reader.Unavailable is null };
        var selfie = new Button { Text = "Start the face check", IsEnabled = false };
        var faceStatus = Ui.Note(capture.Unavailable ?? "Read the chip first. Your face is then checked live and compared with the photo in the chip.");
        var submit = new Button { Text = "Submit for verification", IsEnabled = false };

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
            if (!await FormField.CheckAsync(fields))
            {
                return;
            }

            var key = ChipKeys.For(number.Text?.Trim().ToUpperInvariant() ?? string.Empty, DateOnly.FromDateTime(birth.Date ?? DateTime.Today), DateOnly.FromDateTime(expiry.Date ?? DateTime.Today));
            chipStatus.Text = "Waiting for the passport…";
            var progress = new Progress<ChipReadProgress>(p => chipStatus.Text = p.BytesTotal > 0 ? $"Reading {p.Step}: {p.BytesRead * 100 / p.BytesTotal}%" : "Opening the chip…");
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try
            {
                _chip = await reader.ReadAsync(key, progress, async (read, ct) => await home.ChipChallengeAsync(read.Dg14, read.Dg15, ct), timeout.Token);
            }
            catch
            {
                chipStatus.Text = "Not read. Check the number and dates, then hold the passport still against the phone.";
                throw;
            }

            chipStatus.Text = $"Chip read ({_chip.Read.Protocol}, {_chip.Read.Cipher}): {_chip.Read.Mrz?.GivenNames} {_chip.Read.Mrz?.Surname}"
                + (_chip.Token is null ? string.Empty : ". Authenticity check answered; VNTI checks it.");
            if (_chip.Read.Dg2 is { } dg2 && Lds.Dg2Face(dg2) is { MediaType: "image/jpeg" } face)
            {
                photo.Source = ImageSource.FromStream(() => new MemoryStream(face.Image));
                photo.IsVisible = true;
            }

            selfie.IsEnabled = capture.Unavailable is null;
        });

        selfie.Clicked += async (_, _) => await Ui.RunAsync(this, selfie, async () =>
        {
            _face = await capture.CaptureAsync(await home.StartIdentityCaptureAsync(CancellationToken.None), CancellationToken.None);
            faceStatus.Text = _face is null ? "The face check was cancelled." : "Face check done. Submit now.";
            submit.IsEnabled = _face is not null;
        });

        submit.Clicked += async (_, _) => await Ui.RunAsync(this, submit, async () =>
        {
            if (_face is null || _chip is not { Read: { Dg2: { } portrait } read })
            {
                await DisplayAlertAsync("Not ready", "Read the passport chip and pass the face check first.", "OK");
                return;
            }

            var groups = new Dictionary<int, string> { [1] = Convert.ToBase64String(read.Dg1), [2] = Convert.ToBase64String(portrait) };
            if (read.Dg14 is { } dg14)
            {
                groups[14] = Convert.ToBase64String(dg14);
            }

            if (read.Dg15 is { } dg15)
            {
                groups[15] = Convert.ToBase64String(dg15);
            }

            var chip = new ChipDataInput(Convert.ToBase64String(read.Sod), groups, _chip.Token,
                _chip.Answer?.ActiveAuthenticationSignature is { } signature ? Convert.ToBase64String(signature) : null,
                _chip.Answer?.ChipAuthenticationResponse is { } response ? Convert.ToBase64String(response) : null);
            var face = _face;
            _face = null; // One capture, one use: a retry takes a new one.
            var profile = await home.VerifyIdentityAsync(face, chip, CancellationToken.None);
            var document = profile.Documents.LastOrDefault(d => d.Status == "Active");
            if (document?.ChipStatus == "Verified" && Outcome(profile, "FaceMatch") == "Passed")
            {
                await ChipPortrait.KeepAsync(portrait);
            }

            await DisplayAlertAsync("Verification finished", Explain(profile, document?.ChipStatus), "OK");
            await Navigation.PopAsync();
        });

        Content = Ui.Page(
        [
            Ui.Heading("1. Passport chip"),
            .. fields,
            read,
            chipStatus,
            photo,
            Ui.Note("The chip is required: the live face check compares you with the photo your country signed into it. A passport without a chip cannot be verified in the app."),
            Ui.Heading("2. Face check"),
            selfie,
            faceStatus,
            Ui.Heading("3. Submit"),
            Ui.Note("Sent to VNTI: the chip's security object, data group 1 (the printed data), the photo in the chip, the chip's public keys and its answers to VNTI's copy check, and the reference of the face check. Your country's identity provider compares the photo with your live face and then deletes the session. VNTI does not keep the photo; this phone keeps it encrypted for your trip clearances."),
            submit,
        ]);
    }

    private static string? Outcome(ProfileView profile, string kind) =>
        profile.Evidence.Where(e => e.Kind == kind).OrderByDescending(e => e.ObservedAt).FirstOrDefault()?.Outcome;

    private static string Explain(ProfileView profile, string? chip) => chip switch
    {
        "Verified" when Outcome(profile, "Liveness") != "Passed" => "The identity provider did not confirm a live person. Do the face check again.",
        "Verified" when Outcome(profile, "FaceMatch") != "Passed" => "Your face could not be matched with the photo in the passport chip. Do the face check again in good light.",
        "Verified" => $"Your passport chip and your face were verified. Profile: {profile.Status}.",
        "Unverifiable" => "The chip was read, but your country does not hold the issuing country's certificate yet, so your face was not compared. Try again after it is added.",
        _ => $"The passport chip was not accepted ({chip ?? "none"}), so your face was not compared.",
    };
}
