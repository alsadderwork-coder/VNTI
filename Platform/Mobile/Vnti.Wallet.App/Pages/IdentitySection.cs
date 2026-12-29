namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The live face check (ADR-075, ADR-083): a selfie and nothing else. The passport was read or photographed in its own step
/// before; the home service compares the selfie with that photo. No biometric template exists here.
/// </summary>
internal sealed class IdentitySection : ContentView
{
    private readonly LivePage _page;
    private readonly HomeApi _api;
    private readonly IIdentityCapture _capture;
    private readonly Func<ProfileView, Task> _checked;
    private readonly DocumentView _passport;

    /// <param name="done">Goes on with the profile as the service answered: the next step, or this page with what did not pass.</param>
    public IdentitySection(LivePage page, HomeApi api, IIdentityCapture capture, ProfileView profile, Func<ProfileView, Task> done)
    {
        _page = page;
        _api = api;
        _capture = capture;
        _checked = done;
        _passport = ApplicationRules.Passport(profile)!;
        var verify = new Button { Text = L.T("profile.identity.verify") };
        verify.Clicked += async (_, _) => await Ui.RunAsync(page, verify, VerifyAsync);
        Content = new VerticalStackLayout
        {
            Spacing = 10,
            Children = { new PassportFace(api, _passport), Ui.SectionTitle(L.T("app.face.title")), Ui.Note(capture.Unavailable ?? L.T("app.face.lead")), verify },
        };
    }

    /// <summary>What the traveller should know: a check that is with an officer or, right after a check, what did not pass.</summary>
    /// <param name="justChecked">False when the page is opened later: what failed then may be corrected by now, as on the web.</param>
    public static IEnumerable<IView> News(ProfileView profile, bool justChecked)
    {
        if (ApplicationRules.UnderReview(profile))
        {
            yield return Ui.Notice(L.T("profile.underReview.title"), L.T(profile.Status == "DocumentReview" ? "profile.underReview.document" : "profile.underReview.body"), "Warning");
        }

        if (justChecked && ApplicationRules.IdentityProblem(profile, L.Texts) is { Count: > 0 } problem)
        {
            yield return Ui.Notice(problem[0], string.Join("\n\n", problem.Skip(1)), "Danger");
        }
    }

    private async Task VerifyAsync()
    {
        // The check runs on the saved profile, so details typed on the page are saved first.
        if (_page.Typed)
        {
            await _page.DisplayAlertAsync(L.T("profile.identity.verify"), L.T("app.saveFirst"), L.T("app.ok"));
            return;
        }

        if (_capture.Unavailable is { } reason)
        {
            throw new IdentityCaptureException(reason);
        }

        // One capture, one use: a second try takes a new one.
        if (await _capture.CaptureAsync(await _api.StartIdentityCaptureAsync(CancellationToken.None), CancellationToken.None) is not { } face)
        {
            return;
        }

        // The green tick of the camera screen means only that a living person was there; the check itself runs now.
        Busy.Doing = L.T("app.busy.identity");
        ProfileView profile;
        try
        {
            profile = await _api.VerifyIdentityAsync(face, _passport.WithoutChip ? await PrintedMrz.RecallAsync() : null, CancellationToken.None);
        }
        finally
        {
            Busy.Doing = null;
        }

        if (profile.Status == "Active")
        {
            Ui.Toast(L.T("profile.identity.verified"));
        }

        await _checked(profile);
    }
}
