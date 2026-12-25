using Vnti.Mrtd;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The traveller's one passport (ADR-077), the same fields and rules as the portal (PassportCard.svelte). Until the
/// identity check its fields can be corrected or the passport removed; afterwards it is shown as verified and a new one
/// replaces it. A passport without a chip needs a picture of its photo page for an officer (ADR-079). A picture of the
/// page also fills the fields: the phone reads the two printed lines.
/// </summary>
internal sealed class PassportSection : ContentView
{
    private const int LargestPicture = 3 * 1024 * 1024;
    private static readonly string[] PictureTypes = ["image/jpeg", "image/png"];

    private readonly Page _page;
    private readonly HomeApi _api;
    private readonly IMrzScanner _scanner;
    private readonly ProfileView _profile;
    private readonly DocumentView? _passport;
    private readonly bool _open;
    private readonly bool _history;
    private readonly PersonalSection _personal;
    private readonly Func<Task> _reload;
    private bool _replacing;
    private PickedFile? _picture;
    private ScannedMrz? _scanned;
    private ChoiceBox? _issuer;
    private Entry? _number;
    private DateBox? _expiry;
    private ChoiceBox? _chip;

    /// <param name="reload">Draws the page again after the passport was removed.</param>
    /// <param name="history">Shows the passports that were replaced; only the profile page does.</param>
    public PassportSection(Page page, HomeApi api, IMrzScanner scanner, ProfileView profile, PersonalSection personal, Func<Task> reload, bool history = false)
    {
        _page = page;
        _api = api;
        _scanner = scanner;
        _profile = profile;
        _personal = personal;
        _reload = reload;
        _history = history;
        _passport = ApplicationRules.Passport(profile);
        _open = ApplicationRules.BeforeIdentityCheck(profile);
        Show();
    }

    public IReadOnlyList<FormField> Fields { get; private set; } = [];

    private bool Editing => _open || _passport is null || _replacing;

    /// <summary>The fields show the passport in use so that it can be corrected; a replacement starts empty.</summary>
    private DocumentView? Kept => _open ? _passport : null;

    /// <summary>
    /// Sends the passport only when one of its fields changed, then the picture of its page. The home service is asked
    /// first what it holds, so a second try after a failure repeats nothing.
    /// </summary>
    public async Task SaveAsync()
    {
        var passport = ApplicationRules.Passport(await _api.ProfileAsync(CancellationToken.None));
        if (Editing)
        {
            var typed = new DocumentInput("P", _issuer!.Value!, FieldRules.DocumentNumber(_number!.Text), _expiry!.Value!.Value, _chip!.Value == "no");
            if (passport is null || passport.Number != typed.Number || passport.IssuingCountry != typed.IssuingCountry || passport.ExpiresOn != typed.ExpiresOn || passport.WithoutChip != typed.WithoutChip)
            {
                passport = ApplicationRules.Passport(await _api.SaveDocumentAsync(typed, CancellationToken.None));
                ChipPortrait.Forget();
                PrintedMrz.Forget();
            }
        }

        if (passport is { WithoutChip: true } && _picture is { } picture)
        {
            await _api.SavePassportPageAsync(passport.Id, picture, CancellationToken.None);
            if (_scanned is { } lines)
            {
                await PrintedMrz.KeepAsync(lines.Text);
            }
            else
            {
                PrintedMrz.Forget();
            }
        }
    }

    private void Show()
    {
        List<IView> children = [Ui.SectionTitle(L.T("profile.passport.title")), Ui.Note(L.T(_open ? "profile.passport.lead" : "profile.passport.leadVerified"))];
        List<FormField> fields = [];
        if (_profile is { Status: "CorrectionRequired", PassportCheck: { Status: "PictureRequested" or "Refused" } check })
        {
            children.Add(Ui.Notice(L.T(check.Status == "Refused" ? "profile.passport.refused" : "profile.passport.newPicture"), check.Note, "Danger"));
        }

        if (_passport is { } passport && !_open)
        {
            children.Add(Verified(passport));
            if (passport is { WithoutChip: true, HasPagePicture: false } && !_replacing)
            {
                var missing = PageField(null);
                fields.Add(missing);
                children.Add(missing);
            }

            if (!_replacing && _profile.Status == "Active")
            {
                children.Add(Switch("profile.passport.change", true));
            }
        }

        if (Editing)
        {
            if (_replacing)
            {
                children.Add(Ui.Notice(null, L.T("profile.passport.changeNote"), "Warning"));
            }

            fields.AddRange(Inputs());
            children.Add(ScanButton());
            children.AddRange(fields);
            children.Add(Ui.Note(L.T("profile.documents.testNumbers")));
            if (_replacing)
            {
                children.Add(Switch("profile.passport.keep", false));
            }
            else if (_passport is { } kept)
            {
                children.Add(RemoveButton(kept));
            }
        }

        if (_history && _profile.Documents.Where(d => d is { DocumentType: "P", Status: not "Active" }).ToList() is { Count: > 0 } earlier)
        {
            var list = new VerticalStackLayout { Spacing = 6, Children = { Ui.Note(L.T("profile.passport.previousNote")) } };
            foreach (var d in earlier)
            {
                list.Children.Add(Ui.Fact($"{d.NumberMasked} · {Countries.Name(d.IssuingCountry)}", $"{L.T("profile.documents.expiryDate")}: {L.Date(d.ExpiresOn)} · {L.T("profile.passport.added")}: {L.Date(d.AddedAt)}"));
            }

            children.Add(Ui.Opening(L.T("profile.passport.previous", ("count", earlier.Count)), list));
        }

        Fields = fields;
        Content = Ui.Card([.. children]);
    }

    private static VerticalStackLayout Verified(DocumentView passport)
    {
        var facts = new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                Ui.Fact(L.T("profile.passport.number"), passport.Number ?? passport.NumberMasked),
                Ui.Fact(L.T("profile.passport.issuer"), Countries.Name(passport.IssuingCountry)),
                Ui.Fact(L.T("profile.documents.expiryDate"), L.Date(passport.ExpiresOn)),
            },
        };
        if (passport.WithoutChip)
        {
            facts.Children.Add(Ui.Fact(L.T("profile.passport.chip"), L.T("profile.passport.chipNo")));
        }

        return facts;
    }

    private IEnumerable<FormField> Inputs()
    {
        _issuer = new ChoiceBox(Countries.World(), Kept?.IssuingCountry ?? _personal.Nationality);
        _number = new Entry { Text = Kept?.Number, IsTextPredictionEnabled = false, FlowDirection = FlowDirection.LeftToRight };
        _expiry = new DateBox(Kept?.ExpiresOn, DateOnly.FromDateTime(DateTime.Today.AddDays(1)), DateOnly.FromDateTime(DateTime.Today.AddYears(50)));
        // ADR-079: asked, never assumed.
        _chip = new ChoiceBox([new Choice("yes", L.T("profile.passport.chipYes")), new Choice("no", L.T("profile.passport.chipNo"))], Kept is null ? null : Kept.WithoutChip ? "no" : "yes");
        var picture = PageField(Kept);
        picture.IsVisible = _chip.Value == "no";
        _chip.Changed += (_, _) => picture.IsVisible = _chip.Value == "no";
        return
        [
            FormField.Choice(L.T("profile.passport.issuer"), _issuer),
            FormField.Text(L.T("profile.passport.number"), _number, v => FieldRules.DocumentNumber(v).Length == 0 ? L.T("app.rule.required") : null),
            FormField.Date(L.T("profile.documents.expiryDate"), _expiry),
            FormField.Choice(L.T("profile.passport.chipQuestion"), _chip, hint: L.T("profile.passport.chipHelp"), empty: L.T("profile.passport.chipRequired")),
            picture,
        ];
    }

    /// <summary>The picture of the photo page of a passport without a chip.</summary>
    private FormField PageField(DocumentView? kept)
    {
        var sent = kept is { WithoutChip: true, HasPagePicture: true };
        var state = Ui.Note(_picture?.Name ?? string.Empty);
        var choose = new Button { Text = L.T(sent || _picture is not null ? "apply.docs.replace" : "app.file.add"), Style = Ui.Style("SecondaryButton") };
        var view = new Button { Text = L.T("ui.viewer.view"), Style = Ui.Style("LinkButton"), IsVisible = sent || _picture is not null };
        var field = new FormField(L.T("profile.passport.page"), new VerticalStackLayout { Spacing = 6, Children = { state, choose, view } }, required: true,
            () => sent || _picture is not null ? null : L.T("profile.passport.pageRequired"), L.T("profile.passport.pageHelp"));
        choose.Clicked += async (_, _) => await Ui.RunAsync(_page, choose, async () =>
        {
            if (await TakeAsync(field))
            {
                state.Text = _picture!.Name;
                state.IsVisible = view.IsVisible = true;
                choose.Text = L.T("apply.docs.replace");
            }
        });
        view.Clicked += async (_, _) => await Ui.RunAsync(_page, view, async () =>
        {
            var (type, content) = _picture is { } p ? (p.MediaType, p.Content) : ("image/jpeg", await _api.PassportPageAsync(kept!.Id, CancellationToken.None));
            await ViewerPage.OpenAsync(_page, L.T("profile.passport.page"), type, content);
        });
        return field;
    }

    private Button ScanButton()
    {
        var scan = new Button { Text = L.T("app.scan.button"), Style = Ui.Style("SecondaryButton"), IsVisible = _scanner.IsAvailable };
        scan.Clicked += async (_, _) => await Ui.RunAsync(_page, scan, async () =>
        {
            if (await TakeAsync(null) && _scanned is null)
            {
                await _page.DisplayAlertAsync(L.T("app.scan.button"), L.T("app.scan.notRead"), L.T("app.ok"));
            }
        });
        return scan;
    }

    /// <summary>Takes the picture and reads its two printed lines into the fields. False when no usable picture came back.</summary>
    private async Task<bool> TakeAsync(FormField? field)
    {
        if (await PickedFiles.AskAsync(_page, L.T("profile.passport.page"), PictureTypes, page2400: true) is not { } picture)
        {
            return false;
        }

        var problem = !PictureTypes.Contains(picture.MediaType) ? "profile.passport.pageType" : picture.Content.Length > LargestPicture ? "profile.passport.pageSize" : null;
        if (problem is not null)
        {
            if (field is null)
            {
                await _page.DisplayAlertAsync(L.T("app.notCompleted"), L.T(problem), L.T("app.ok"));
            }
            else
            {
                field.Fail(L.T(problem));
            }

            return false;
        }

        _picture = picture;
        _scanned = _scanner.IsAvailable ? await _scanner.ReadAsync(picture.Content, CancellationToken.None) : null;
        field?.Changed();
        if (_scanned?.Data is { } mrz && Editing)
        {
            Fill(mrz);
            if (_personal.DateOfBirth is { } birth && birth != mrz.DateOfBirth)
            {
                await _page.DisplayAlertAsync(L.T("app.scan.button"), L.T("app.scan.birthDiffers"), L.T("app.ok"));
            }
        }

        return true;
    }

    private void Fill(MrzData mrz)
    {
        // German passports print the single letter D; the home service holds DEU.
        var state = mrz.IssuingState.Replace("<", string.Empty, StringComparison.Ordinal);
        if (Countries.Find(state == "D" ? "DEU" : state) is { } issuer)
        {
            _issuer!.Set(issuer.Alpha3);
        }

        _number!.Text = mrz.DocumentNumber;
        if (mrz.DateOfExpiry > DateOnly.FromDateTime(DateTime.Today))
        {
            _expiry!.Set(mrz.DateOfExpiry);
        }
    }

    private Button Switch(string text, bool replacing)
    {
        var button = new Button { Text = L.T(text), Style = Ui.Style("SecondaryButton") };
        button.Clicked += (_, _) =>
        {
            _replacing = replacing;
            _picture = null;
            _scanned = null;
            Show();
        };
        return button;
    }

    private Button RemoveButton(DocumentView passport)
    {
        var remove = new Button { Text = L.T("profile.passport.remove"), Style = Ui.Style("DangerButton") };
        remove.Clicked += async (_, _) => await Ui.RunAsync(_page, remove, async () =>
        {
            if (await _page.DisplayAlertAsync(L.T("profile.passport.remove"), L.T("profile.passport.removeBody"), L.T("profile.passport.remove"), L.T("ui.cancel")))
            {
                await _api.RemoveDocumentAsync(passport.Id, CancellationToken.None);
                ChipPortrait.Forget();
                PrintedMrz.Forget();
                Ui.Toast(L.T("profile.passport.removed"));
                await _reload();
            }
        });
        return remove;
    }
}
