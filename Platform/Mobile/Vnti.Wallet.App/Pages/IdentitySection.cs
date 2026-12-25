using Vnti.Mrtd;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The identity check on the phone (ADR-027, ADR-075, ADR-079). With a chip: read it over NFC with the passport number and
/// dates of the profile, then a live face check with the home country's provider, compared with the chip's photo. Without
/// one: the live face check, and an officer compares it with the picture of the passport page. The app keeps the chip's
/// photo encrypted for trip clearances; no biometric template exists here.
/// </summary>
internal sealed class IdentitySection : ContentView
{
    private readonly LivePage _page;
    private readonly HomeApi _api;
    private readonly IPassportChipReader _reader;
    private readonly IIdentityCapture _capture;
    private readonly Func<Task> _checked;
    private readonly DocumentView _passport;
    private readonly DateOnly _birth;
    private ChipReadOutcome? _chip;

    /// <param name="done">Draws the page again once the service has answered.</param>
    public IdentitySection(LivePage page, HomeApi api, IPassportChipReader reader, IIdentityCapture capture, ProfileView profile, Func<Task> done)
    {
        _page = page;
        _api = api;
        _reader = reader;
        _capture = capture;
        _checked = done;
        _passport = ApplicationRules.Passport(profile)!;
        _birth = profile.Personal!.DateOfBirth;
        var verify = new Button { Text = L.T("profile.identity.verify"), IsEnabled = _passport.WithoutChip };
        verify.Clicked += async (_, _) => await Ui.RunAsync(page, verify, VerifyAsync);
        var stack = new VerticalStackLayout { Spacing = 10 };
        if (!_passport.WithoutChip)
        {
            foreach (var view in Chip(() => verify.IsEnabled = true))
            {
                stack.Children.Add(view);
            }
        }

        stack.Children.Add(Ui.Note(capture.Unavailable ?? L.T("app.face.lead")));
        stack.Children.Add(verify);
        Content = stack;
    }

    /// <summary>Whether the profile has what the check needs, and nobody is looking at it.</summary>
    public static bool CanVerify(ProfileView profile) => profile.Personal is not null && ApplicationRules.PassportReady(profile) && !ApplicationRules.UnderReview(profile);

    /// <summary>What the traveller should know about an earlier check: with an officer, or which part did not pass.</summary>
    public static IEnumerable<IView> News(ProfileView profile)
    {
        if (ApplicationRules.UnderReview(profile))
        {
            yield return Ui.Notice(L.T("profile.underReview.title"), L.T(profile.Status == "DocumentReview" ? "profile.underReview.document" : "profile.underReview.body"), "Warning");
        }

        // Before the first check there is nothing to report.
        if (profile.Evidence.Count > 0 && ApplicationRules.IdentityProblem(profile, L.Texts) is { Count: > 0 } problem)
        {
            yield return Ui.Notice(problem[0], string.Join("\n\n", problem.Skip(1)), "Danger");
        }

        foreach (var e in profile.Evidence.Where(e => e is { Kind: "DocumentDataMatch", Mismatches.Count: > 0 }))
        {
            yield return Ui.Notice(null, L.T("profile.identity.mismatch", ("fields", L.Join(e.Mismatches!.Select(m => L.T($"profile.identity.field.{m}"))))), "Danger");
        }
    }

    private IEnumerable<View> Chip(Action whenRead)
    {
        var status = Ui.Note(_reader.Unavailable ?? L.T("app.chip.lead"));
        var photo = new Image { HeightRequest = 160, IsVisible = false, Aspect = Aspect.AspectFit };
        SemanticProperties.SetDescription(photo, L.T("profile.photos.passport"));
        var read = new Button { Text = L.T("app.chip.read"), IsEnabled = _reader.Unavailable is null };
        read.Clicked += async (_, _) => await Ui.RunAsync(_page, read, async () =>
        {
            if (!await SavedAsync())
            {
                return;
            }

            status.Text = L.T("app.chip.waiting");
            var progress = new Progress<ChipReadProgress>(p => status.Text = p.BytesTotal > 0 ? L.T("app.chip.reading", ("percent", p.BytesRead * 100 / p.BytesTotal)) : L.T("app.chip.opening"));
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try
            {
                // Nothing is typed again: the key is what the profile holds, so a wrong number or date is corrected there.
                var key = new MrzKey(_passport.Number!, _birth, _passport.ExpiresOn);
                _chip = await _reader.ReadAsync(key, progress, async (chip, ct) => await _api.ChipChallengeAsync(chip.Dg14, chip.Dg15, ct), timeout.Token);
            }
            catch
            {
                status.Text = L.T("app.chip.retry");
                throw;
            }

            status.Text = L.T("app.chip.done");
            if (_chip.Read.Dg2 is { } dg2 && Lds.Dg2Face(dg2) is { MediaType: "image/jpeg" } face)
            {
                photo.Source = ImageSource.FromStream(() => new MemoryStream(face.Image));
                photo.IsVisible = true;
            }

            whenRead();
        });
        return [Ui.SectionTitle(L.T("profile.passport.chip")), status, read, photo, Ui.SectionTitle(L.T("app.face.title"))];
    }

    private async Task VerifyAsync()
    {
        if (!await SavedAsync())
        {
            return;
        }

        if (_capture.Unavailable is { } reason)
        {
            throw new IdentityCaptureException(reason);
        }

        if (!_passport.WithoutChip && _chip is not { Read.Dg2: not null })
        {
            await _page.DisplayAlertAsync(L.T("app.face.title"), L.T("app.chip.first"), L.T("app.ok"));
            return;
        }

        // One capture, one use: a second try takes a new one.
        if (await _capture.CaptureAsync(await _api.StartIdentityCaptureAsync(CancellationToken.None), CancellationToken.None) is not { } face)
        {
            return;
        }

        var profile = await _api.VerifyIdentityAsync(face, Payload(_chip), _passport.WithoutChip ? await PrintedMrz.RecallAsync() : null, CancellationToken.None);
        if (_chip?.Read.Dg2 is { } portrait && ApplicationRules.Passport(profile)?.ChipStatus == "Verified"
            && profile.Evidence.Where(e => e.Kind == "FaceMatch").MaxBy(e => e.ObservedAt)?.Outcome == "Passed")
        {
            await ChipPortrait.KeepAsync(portrait);
        }

        if (profile.Status == "Active")
        {
            Ui.Toast(L.T("profile.identity.verified"));
        }

        await _checked();
    }

    /// <summary>The check runs on the saved profile, so details typed on the page are saved first.</summary>
    private async Task<bool> SavedAsync()
    {
        if (_page.Typed)
        {
            await _page.DisplayAlertAsync(L.T("profile.identity.verify"), L.T("app.saveFirst"), L.T("app.ok"));
        }

        return !_page.Typed;
    }

    private static ChipDataInput? Payload(ChipReadOutcome? chip)
    {
        if (chip is not { Read: { Dg2: { } portrait } read })
        {
            return null;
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

        return new ChipDataInput(Convert.ToBase64String(read.Sod), groups, chip.Token,
            chip.Answer?.ActiveAuthenticationSignature is { } signature ? Convert.ToBase64String(signature) : null,
            chip.Answer?.ChipAuthenticationResponse is { } response ? Convert.ToBase64String(response) : null);
    }
}
