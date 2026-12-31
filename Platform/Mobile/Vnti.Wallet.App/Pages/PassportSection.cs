using Vnti.Mrtd;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The traveller's one passport (ADR-077) as its own step (ADR-083): the phone reads the chip once, which gives the name,
/// the date of birth and the passport's details, and it is not asked for again. A passport without a chip, or one whose chip
/// this phone could not read after a try, needs a picture of its photo page for an officer (ADR-079). Until the identity
/// check the passport can be removed; afterwards it is shown as verified and a new one replaces it.
/// </summary>
internal sealed class PassportSection : ContentView
{
    private const int LargestPicture = 3 * 1024 * 1024;
    private static readonly string[] PictureTypes = ["image/jpeg", "image/png"];

    /// <summary>
    /// The passport whose page picture was sent in this round, after its chip failed. A new application or another account
    /// starts with the chip again (ADR-089): the last identity check is part of the key.
    /// </summary>
    private static (Guid Passport, DateTimeOffset? Checked)? _pageSent;

    private readonly LivePage _page;
    private readonly HomeApi _api;
    private readonly IPassportChipReader _reader;
    private readonly IMrzScanner _scanner;
    private readonly ProfileView _profile;
    private readonly DocumentView? _passport;
    private readonly bool _open;
    private readonly bool _history;
    private readonly PersonalSection _personal;
    private readonly Func<Task> _reload;
    /// <summary>A read of the chip failed on this page, so the picture of the page is offered as an alternative.</summary>
    private bool _chipFailed;
    private Way _way;
    /// <summary>"I'm not sure" was chosen: the way of the chip, and the choice stays visible.</summary>
    private bool _unsure;
    private bool _replacing;
    private PickedFile? _picture;
    private ScannedMrz? _scanned;
    private Entry? _number;
    private DateBox? _birth;
    private DateBox? _expiry;
    private FormField? _pageField;

    /// <param name="reload">Draws the page again after the chip was read or the passport was removed.</param>
    /// <param name="history">Shows the passports that were replaced; only the profile page does.</param>
    public PassportSection(LivePage page, HomeApi api, IPassportChipReader reader, IMrzScanner scanner, ProfileView profile, PersonalSection personal, Func<Task> reload, bool history = false)
    {
        _page = page;
        _api = api;
        _reader = reader;
        _scanner = scanner;
        _profile = profile;
        _personal = personal;
        _reload = reload;
        _history = history;
        _passport = ApplicationRules.Passport(profile);
        // ADR-086: for a new application the passport is read again, starting from what is known of it.
        _open = ApplicationRules.BeforeIdentityCheck(profile) || (profile.IdentityCheckDue && !history);
        _way = Kept switch { null => Way.Unknown, { ChipUnreadable: true } kept when profile.IdentityCheckDue && _pageSent != Round(kept) => Way.Chip, { ChipUnreadable: true } => Way.Unreadable, { WithoutChip: true } => Way.NoChip, _ => Way.Chip };
        Show();
    }

    /// <summary>How the home service gets to know the passport. ADR-079: asked, never assumed.</summary>
    private enum Way
    {
        Unknown,
        Chip,
        NoChip,
        Unreadable,
    }

    public IReadOnlyList<FormField> Fields { get; private set; } = [];

    private (Guid, DateTimeOffset?) Round(DocumentView passport) => (passport.Id, _profile.Evidence.Count == 0 ? null : _profile.Evidence.Max(e => e.ObservedAt));

    private bool Editing => _open || _passport is null || _replacing;

    /// <summary>The fields show the passport in use so that it can be corrected; a replacement starts empty.</summary>
    private DocumentView? Kept => _open ? _passport : null;

    /// <summary>
    /// Sends a passport whose chip was not read, when one of its fields changed, then the picture of its page. The home
    /// service is asked first what it holds, so a second try after a failure repeats nothing. False when the picture was not
    /// accepted, which its field says. A chip was sent when it was read.
    /// </summary>
    public async Task<bool> SaveAsync()
    {
        var passport = ApplicationRules.Passport(await _api.ProfileAsync(CancellationToken.None));
        if (Editing)
        {
            if (_way is not (Way.NoChip or Way.Unreadable))
            {
                return true;
            }

            var typed = new DocumentInput("P", null, FieldRules.DocumentNumber(_number!.Text), _expiry!.Value!.Value, WithoutChip: true, _way == Way.Unreadable);
            if (passport is null || passport.Number != typed.Number || passport.ExpiresOn != typed.ExpiresOn || !passport.WithoutChip || passport.ChipUnreadable != typed.ChipUnreadable)
            {
                passport = await _api.SaveDocumentAsync(typed, CancellationToken.None);
                ChipPortrait.Forget();
                PrintedMrz.Forget();
            }
        }

        if (passport is { WithoutChip: true } && _picture is { } picture)
        {
            try
            {
                await _api.SavePassportPageAsync(passport.Id, picture, CancellationToken.None);
            }
            catch (HomeException e) when (e.Code == "no-face")
            {
                _pageField!.Fail(L.T("profile.passport.noFace"));
                await _pageField.RevealAsync();
                return false;
            }

            if (_scanned is { } lines)
            {
                await PrintedMrz.KeepAsync(lines.Text);
            }
            else
            {
                PrintedMrz.Forget();
            }
        }

        if (Editing && _way == Way.Unreadable && passport is not null)
        {
            _pageSent = Round(passport);
        }

        return true;
    }

    private void Show()
    {
        List<IView> children = [Ui.SectionTitle(L.T("profile.passport.title")), Ui.Note(L.T(_open ? "profile.passport.lead" : "profile.passport.leadVerified"))];
        List<FormField> fields = [];
        // Name and date of birth come from the chip, so they show once it was read.
        _personal.IsVisible = !_open || _way is Way.NoChip or Way.Unreadable || Kept is { ChipRead: true };
        if (_profile is { Status: "CorrectionRequired", PassportCheck: { Status: "PictureRequested" or "Refused" } check })
        {
            children.Add(Ui.Notice(L.T(check.Status == "Refused" ? "profile.passport.refused" : "profile.passport.newPicture"), check.Note, "Danger"));
        }

        if (_passport is { } passport && !_open)
        {
            children.Add(Facts(passport));
            if (passport is { WithoutChip: true, HasPagePicture: false } && !_replacing)
            {
                fields.Add(PageField(null));
                children.Add(fields[0]);
            }

            if (!_replacing && _profile.Status == "Active")
            {
                if (_history && !passport.WithoutChip)
                {
                    children.Add(ReadAgain(passport));
                }

                children.Add(Switch("profile.passport.change", true));
            }
        }

        if (Editing)
        {
            if (_replacing)
            {
                children.Add(Ui.Notice(null, L.T("profile.passport.changeNote"), "Warning"));
            }

            if (Kept is { ChipRead: true } read)
            {
                children.Add(Ui.Notice(L.T("app.passport.read"), L.T("app.passport.readBody"), "Success"));
                children.Add(Facts(read));
                children.Add(new PassportFace(_api, read));
            }
            else
            {
                children.AddRange(Asked(fields));
            }

            if (_replacing)
            {
                children.Add(Switch("profile.passport.keep", false));
            }
            else if (_passport is { } kept && ApplicationRules.BeforeIdentityCheck(_profile))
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

    /// <summary>What is asked of a passport that is not read yet: whether it has a chip, then only what that way needs.</summary>
    private List<IView> Asked(List<FormField> fields)
    {
        var chip = new ChipChoice(_way switch { Way.Unknown => null, Way.NoChip => ChipChoice.No, _ => _unsure ? ChipChoice.Unsure : ChipChoice.Yes });
        chip.Changed += (_, _) =>
        {
            _unsure = chip.Value == ChipChoice.Unsure;
            Go(chip.Value == ChipChoice.No ? Way.NoChip : Way.Chip);
        };
        fields.Add(new FormField(L.T("profile.passport.chipQuestion"), chip, required: true, () => chip.Value is null ? L.T("profile.passport.chipRequired") : null));
        List<IView> views = [fields[0]];
        if (_way == Way.Unknown)
        {
            return views;
        }

        // Kept while the traveller goes from one way to another.
        _number = new Entry { Text = _number?.Text ?? Kept?.Number, IsTextPredictionEnabled = false, FlowDirection = FlowDirection.LeftToRight };
        _expiry = new DateBox(_expiry?.Value ?? Kept?.ExpiresOn, DateOnly.FromDateTime(DateTime.Today.AddDays(1)), DateOnly.FromDateTime(DateTime.Today.AddYears(50)));
        _birth = new DateBox(_birth?.Value ?? _personal.DateOfBirth, new DateOnly(1900, 1, 1), DateOnly.FromDateTime(DateTime.Today));
        var number = FormField.Text(L.T("profile.passport.number"), _number, v => FieldRules.DocumentNumber(v).Length == 0 ? L.T("app.rule.required") : null);
        var expiry = FormField.Date(L.T("profile.documents.expiryDate"), _expiry);
        if (_way == Way.Chip)
        {
            FormField[] key = [number, FormField.Date(L.T("field.dateOfBirth"), _birth), expiry];
            var section = new ChipSection(_page, _reader, _personal.Nationality, () => FormField.CheckAsync(key),
                (progress, limit) => _reader.ReadAsync(new MrzKey(FieldRules.DocumentNumber(_number.Text), _birth.Value!.Value, _expiry.Value!.Value), progress, async (read, ct) => await _api.ChipChallengeAsync(read.Dg14, read.Dg15, ct), limit),
                TakeOverAsync,
                new ChipDetails(
                    () => [(L.T("profile.passport.number"), FieldRules.DocumentNumber(_number.Text)), (L.T("field.dateOfBirth"), L.Date(_birth.Value!.Value)), (L.T("profile.documents.expiryDate"), L.Date(_expiry.Value!.Value))],
                    async () =>
                    {
                        await TakeAsync(null);
                        await number.RevealAsync();
                    },
                    _scanner.IsAvailable,
                    async () =>
                    {
                        await number.RevealAsync();
                        _number.Focus();
                    }));
            // The step is not done before the chip was read, whatever else is filled in.
            fields.Add(new FormField(null, section, required: true, () => L.T("app.chip.first")));
            var instead = Instead();
            // Only after a try that failed, or at once on a phone that cannot read any chip.
            instead.IsVisible = _chipFailed || _reader is { Unavailable: not null, TurnOn: null };
            section.Failed += (_, _) => instead.IsVisible = _chipFailed = true;
            views.AddRange([Ui.Note(L.T("app.passport.key")), ScanButton(), ScanNote(), .. key, fields[^1], instead]);
            return views;
        }

        if (_way == Way.Unreadable)
        {
            views.Add(Ui.Notice(null, L.T("app.passport.unreadBody"), "Warning"));
            views.Add(Ui.Pressed(new Button { Text = L.T("app.passport.useChip"), Style = Ui.Style("SecondaryButton") }, () => GoAsync(Way.Chip)));
        }

        fields.AddRange([PageField(Kept), number, expiry]);
        views.AddRange(fields.Skip(1));
        if (Kept is { HasPagePicture: true } pictured)
        {
            views.Add(new PassportFace(_api, pictured));
        }

        views.Add(Ui.Note(L.T("profile.documents.testNumbers")));
        return views;
    }

    private VerticalStackLayout Instead() => new()
    {
        Spacing = 8,
        Children =
        {
            Ui.Notice(L.T("app.passport.unread"), L.T("app.passport.unreadBody"), "Warning"),
            Ui.Pressed(new Button { Text = L.T("app.passport.usePage"), Style = Ui.Style("SecondaryButton") }, () => GoAsync(Way.Unreadable)),
        },
    };

    private Task GoAsync(Way way)
    {
        Go(way);
        return Task.CompletedTask;
    }

    private void Go(Way way)
    {
        _way = way;
        _page.Typed = true;
        Show();
    }

    /// <summary>Hands the chip to the home service, which checks it, and keeps its photo on this phone for trips.</summary>
    private async Task TakeOverAsync(ChipReadOutcome chip)
    {
        await SendAsync(_api, chip);
        await _reload();
        Ui.Toast(L.T("app.chip.done"));
    }

    private static async Task SendAsync(HomeApi api, ChipReadOutcome chip)
    {
        await api.ReadPassportAsync(chip.Data(), CancellationToken.None);
        if (chip.Read.Dg2 is { } portrait)
        {
            await ChipPortrait.KeepAsync(portrait);
        }

        PrintedMrz.Forget();
    }

    /// <summary>Reads the chip of the passport in use again: its details open the chip, so nothing is typed.</summary>
    /// <param name="done">Goes on once the home service has the chip.</param>
    public static VerticalStackLayout ReadKnown(LivePage page, HomeApi api, IPassportChipReader reader, DocumentView passport, DateOnly birth, Func<Task> done, string lead)
    {
        var section = new ChipSection(page, reader, passport.IssuingCountry, () => Task.FromResult(true),
            (progress, limit) => reader.ReadAsync(new MrzKey(passport.Number!, birth, passport.ExpiresOn), progress, async (read, ct) => await api.ChipChallengeAsync(read.Dg14, read.Dg15, ct), limit),
            async chip =>
            {
                await SendAsync(api, chip);
                await done();
                Ui.Toast(L.T("app.chip.done"));
            });
        return new VerticalStackLayout { Spacing = 8, Children = { Ui.Note(lead), section } };
    }

    /// <summary>A new or changed phone does not have the chip's photo, which a trip needs. Shown only then.</summary>
    private VerticalStackLayout ReadAgain(DocumentView passport)
    {
        if (passport.Number is null || _personal.DateOfBirth is not { } birth)
        {
            return new VerticalStackLayout { IsVisible = false };
        }

        var again = Ui.Opening(L.T("app.passport.readAgain"), ReadKnown(_page, _api, _reader, passport, birth, _reload, L.T("app.passport.readAgainBody")));
        again.IsVisible = false;
        _ = ShowAsync();
        return again;

        async Task ShowAsync() => again.IsVisible = await ChipPortrait.RecallAsync() is null;
    }

    private static VerticalStackLayout Facts(DocumentView passport)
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
            facts.Children.Add(Ui.Fact(L.T("profile.passport.chip"), L.T(passport.ChipUnreadable ? "profile.passport.chipUnread" : "profile.passport.chipNo")));
        }

        return facts;
    }

    /// <summary>The picture of the photo page of a passport without a chip.</summary>
    private FormField PageField(DocumentView? kept)
    {
        var sent = kept is { WithoutChip: true, HasPagePicture: true };
        var choose = new Button { Text = L.T(sent || _picture is not null ? "apply.docs.replace" : "app.file.add"), Style = Ui.Style("SecondaryButton") };
        var view = Icon.View(_page, L.T("ui.viewer.open", ("name", L.T("profile.passport.page"))), async () =>
        {
            var (type, content) = _picture is { } p ? (p.MediaType, p.Content) : ("image/jpeg", await _api.PassportPageAsync(kept!.Id, CancellationToken.None));
            await ViewerPage.OpenAsync(_page, L.T("profile.passport.page"), type, content);
        });
        var line = Ui.FileLine(_picture?.Name ?? L.T("profile.passport.page"), view);
        line.IsVisible = sent || _picture is not null;
        var field = _pageField = new FormField(L.T("profile.passport.page"), new VerticalStackLayout { Spacing = 6, Children = { line, choose } }, required: true,
            () => sent || _picture is not null ? null : L.T("profile.passport.pageRequired"), L.T("profile.passport.pageHelp"));
        choose.Clicked += async (_, _) => await Ui.RunAsync(_page, choose, async () =>
        {
            if (await TakeAsync(field))
            {
                ((Label)line.Children[0]).Text = _picture!.Name;
                line.IsVisible = true;
                choose.Text = L.T("apply.docs.replace");
            }
        });
        return field;
    }

    /// <summary>The scan reads the printed lines on the phone. Only the alternative after a failed read sends a picture.</summary>
    private Label ScanNote()
    {
        var note = Ui.Note(L.T("app.scan.note"));
        note.IsVisible = _scanner.IsAvailable;
        return note;
    }

    private Button ScanButton()
    {
        var scan = new Button { Text = L.T("app.scan.button"), Style = Ui.Style("SecondaryButton"), IsVisible = _scanner.IsAvailable };
        scan.Clicked += async (_, _) => await Ui.RunAsync(_page, scan, async () =>
        {
            await TakeAsync(null);
        });
        return scan;
    }

    /// <summary>Takes the picture and reads its two printed lines into the fields. False when no usable picture came back.</summary>
    /// <param name="field">The field whose picture is sent; without one the picture is only read here and then forgotten.</param>
    private async Task<bool> TakeAsync(FormField? field)
    {
        if (await PickedFiles.AskAsync(_page, L.T(field is null ? "app.scan.button" : "profile.passport.page"), PictureTypes, page2400: true) is not { } picture)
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

        var scanned = _scanner.IsAvailable ? await _scanner.ReadAsync(picture.Content, CancellationToken.None) : null;
        if (field is not null)
        {
            _picture = picture;
            _scanned = scanned;
            field.Changed();
        }
        else if (scanned?.Data is null)
        {
            await _page.DisplayAlertAsync(L.T("app.scan.button"), L.T("app.scan.notReadOnly"), L.T("app.ok"));
        }

        if (scanned?.Data is { } mrz && Editing)
        {
            Fill(mrz);
            if (_personal.IsVisible && _personal.DateOfBirth is { } birth && birth != mrz.DateOfBirth)
            {
                await _page.DisplayAlertAsync(L.T("app.scan.button"), L.T("app.scan.birthDiffers"), L.T("app.ok"));
            }
        }

        return true;
    }

    private void Fill(MrzData mrz)
    {
        _number!.Text = mrz.DocumentNumber;
        if (mrz.DateOfExpiry > DateOnly.FromDateTime(DateTime.Today))
        {
            _expiry!.Set(mrz.DateOfExpiry);
        }

        _birth!.Set(mrz.DateOfBirth);
        if (_way != Way.Chip)
        {
            _personal.Fill(mrz);
        }
    }

    private Button Switch(string text, bool replacing)
    {
        var button = new Button { Text = L.T(text), Style = Ui.Style("SecondaryButton") };
        button.Clicked += async (_, _) =>
        {
            // Reading the chip draws the page again, so what else was typed on it is saved first.
            if (replacing && _page.Typed)
            {
                await _page.DisplayAlertAsync(L.T(text), L.T("app.saveFirst"), L.T("app.ok"));
                return;
            }

            _replacing = replacing;
            _way = replacing ? Way.Unknown : _way;
            _unsure = false;
            _chipFailed = false;
            _picture = null;
            _scanned = null;
            _number = null;
            _expiry = null;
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
