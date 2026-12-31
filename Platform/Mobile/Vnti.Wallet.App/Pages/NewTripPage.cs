using System.Globalization;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The clearance of one trip on its own page (ADR-098), the same fields and rules as the portal's: a trip under a granted
/// pre-clearance, within the destination's window before departure and up to its longest stay. ADR-087: the trip's details,
/// then the identity check with a new selfie, and only then the payment, when the traveller's nationality needs an entry
/// right. Afterwards the list of trips opens. The app never reads e-mail or calendars.
/// </summary>
internal sealed class NewTripPage : LivePage
{
    private static readonly string[] Modes = ["air", "sea", "land"];
    private readonly HomeApi _api;
    private readonly IIdentityCapture _capture;
    private readonly VerticalStackLayout _form = new() { Spacing = 14 };
    private readonly VerticalStackLayout _entry = new() { Spacing = 10 };
    private IReadOnlyList<TripClearanceOption> _options = [];
    private IReadOnlyList<TripView> _trips = [];
    private DocumentView? _passport;
    private Guid? _chosen;

    /// <param name="draft">The approval the trip is for, when the page was opened from it.</param>
    public NewTripPage(IServiceProvider services, Guid? draft = null)
    {
        _api = services.GetRequiredService<HomeApi>();
        _capture = services.GetRequiredService<IIdentityCapture>();
        _chosen = draft;
        Title = L.T("trips.new");
        Content = Ui.Page(_form);
    }

    private TripClearanceOption? Option => _options.FirstOrDefault(o => o.DraftId == _chosen) ?? (_options.Count > 0 ? _options[0] : null);

    protected override async Task LoadAsync()
    {
        var trips = _api.TripsAsync(CancellationToken.None);
        var options = _api.TripOptionsAsync(CancellationToken.None);
        var profile = _api.ProfileAsync(CancellationToken.None);
        await Task.WhenAll(trips, options, profile);
        _passport = ApplicationRules.Passport(await profile);
        _trips = await trips;
        _options = await options;
        Show();
    }

    /// <summary>The list, also when the page was opened from an application.</summary>
    private async Task BackToListAsync()
    {
        Typed = false;
        await Navigation.PopAsync();
        await Shell.Current.GoToAsync(AppShell.Trips);
    }

    private void Show()
    {
        _form.Children.Clear();
        if (Option is not { } option)
        {
            _form.Children.Add(Ui.Empty(L.T("trips.noGranted")));
            return;
        }

        var where = new ChoiceBox([.. _options.Select(o => new Choice(o.DraftId.ToString(), Countries.Name(o.Destination)))], option.DraftId.ToString());
        where.Changed += (_, _) =>
        {
            // The form follows the chosen approval: its destination's purposes, window, longest stay and entry right.
            _chosen = Guid.TryParse(where.Value, out var id) ? id : null;
            Show();
        };
        ShowEntryRight(option);
        _form.Children.Add(Ui.Card(FormField.Choice(L.T("trips.application"), where), _entry));
        if (option.Passport is { Replaced: true })
        {
            _form.Children.Add(Ui.Notice(null, L.T("trips.passport.replaced"), "Danger"));
            _form.Children.Add(Ui.Pressed(new Button { Text = L.T("trips.passport.toApplications") }, () => Shell.Current.GoToAsync(AppShell.Applications)));
            return;
        }

        // One trip at a time waits for the entry right of a country.
        _form.Children.Add(_trips.Any(t => t.Status == "waitingEntryRight" && t.DraftId == option.DraftId) ? Ui.Notice(null, L.T("trips.waiting.other")) : TripForm(option));
    }

    private Border TripForm(TripClearanceOption option)
    {
        var maxStay = option.MaxStayDays > 0 ? option.MaxStayDays : 365;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var purpose = new ChoiceBox([.. option.Purposes.Select(p => new Choice(p.Code, L.Pick(p.Label, fallback: p.Code)))], placeholder: L.T("trips.purposeChoose"));
        var mode = new ChoiceBox([.. Modes.Select(m => new Choice(m, L.T($"trips.mode.{m}")))], Modes[0]);
        // ADR-097: days only, as in the traveller's own calendar.
        var last = DateOnly.FromDateTime(DateTime.Now.AddHours(option.WindowHours));
        var leaving = new DateBox(null, today, last);
        var arrival = new DateBox(null, today, today.AddYears(1));
        var stay = new Entry { Keyboard = Keyboard.Numeric, MaxLength = 3 };
        var service = new Entry { MaxLength = 12, FlowDirection = FlowDirection.LeftToRight };
        var booking = new Entry { MaxLength = 12, FlowDirection = FlowDirection.LeftToRight };
        var departure = FormField.Date(L.T("trips.departure"), leaving);
        FormField purposes = FormField.Choice(L.T("trips.purpose"), purpose), modes = FormField.Choice(L.T("trips.mode"), mode);
        var arriving = new FormField(L.T("trips.arrival"), arrival, required: true, () => arrival.Value switch
        {
            null => L.T("app.rule.date"),
            // ADR-093: the passport must still be valid on the day of arrival.
            { } day when option.Passport is { } p && p.ExpiresOn < day => L.T("trips.passport.expiresBefore", ("when", L.Date(p.ExpiresOn))),
            _ => null,
        });
        // ADR-074, ADR-087: chosen with the details, paid only after the identity check.
        var (entryField, entryType) = option is { EntryRightReady: false, EntryTypes: { Count: > 0 } types } ? EntryChoice(option, types) : (null, () => null);
        FormField[] rest =
        [
            FormField.Text(L.T("trips.stay"), stay, v => L.Rules.WholeNumber(v, 1, maxStay)),
            FormField.Text(L.T("trips.service"), service, required: false),
            FormField.Text(L.T("trips.booking"), booking, required: false),
        ];
        FormField[] fields = [.. entryField is null ? Array.Empty<FormField>() : [entryField], purposes, modes, departure, arriving, .. rest];
        var confirmed = new CheckBox();
        var confirm = new FormField(null, Ui.Tick(confirmed, FormField.Caption(L.T("trips.passport.confirm"), required: true)), required: true, () => confirmed.IsChecked ? null : L.T("trips.passport.confirmFirst"));
        var submit = new Button { Text = L.T("trips.submit") };
        submit.Clicked += async (_, _) => await Ui.RunAsync(this, submit, async () =>
        {
            if (!await FormField.CheckAsync(option.Passport is null ? fields : [.. fields, confirm]) || await SelfieAsync() is not { } identity)
            {
                return;
            }

            TripView trip;
            try
            {
                trip = await _api.AddTripAsync(option.DraftId, mode.Value!, Blank(service), arrival.Value!.Value, Blank(booking), leaving.Value!.Value, purpose.Value!,
                int.Parse(stay.Text.Trim(), CultureInfo.InvariantCulture), identity.Face, identity.Portrait, entryType(), confirmed.IsChecked, CancellationToken.None);
            }
            catch (HomeException e) when (e.Code is "passport-changed" or "passportConfirmed")
            {
                await DisplayAlertAsync(L.T("app.notCompleted"), L.T(e.Code == "passport-changed" ? "trips.passport.replaced" : "trips.passport.confirmFirst"), L.T("app.ok"));
                if (e.Code == "passport-changed")
                {
                    await LoadAgainAsync();
                }

                return;
            }

            if (trip.Status == "waitingEntryRight")
            {
                Ui.Toast(L.T("trips.addedWaiting"));
                // Straight to the country's payment page when it is ready; otherwise the list looks again and goes there.
                if (await Payments.CheckoutOfEntryRightAsync(_api, trip.Id) is { } checkout)
                {
                    await Payments.PayAsync(this, _api, checkout);
                }
                else
                {
                    TripsPage.ToPay = trip.Id;
                }
            }
            else
            {
                Ui.Toast(L.T("trips.added"));
            }

            await BackToListAsync();
        });
        IView[] entryRight = entryField is null ? [] : [Ui.SectionTitle(L.T("trips.entry.title", ("country", Countries.Name(option.Destination))))];
        IView[] passport = option.Passport is { } with ? [Passport(with, arrival, confirmed, confirm)] : [];
        return Ui.Card([.. entryRight, .. entryField is null ? Array.Empty<IView>() : [entryField], new SideBySide(purposes, modes), new SideBySide(departure, arriving), .. rest, .. passport, submit]);
    }

    /// <summary>
    /// ADR-093, ADR-097: the passport of the approval as one card, filled in and locked, with its photo and the confirmation
    /// in it; the trip is asked for with this one and no other. It says at once when it ends before the arrival.
    /// </summary>
    private Border Passport(TripPassportView passport, DateBox arrival, CheckBox confirmed, FormField confirm)
    {
        var title = new Label { Text = L.T("trips.passport.title"), FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = Colors.White };
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
        var country = new Label { Text = Countries.Name(passport.IssuingCountry), FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, VerticalOptions = LayoutOptions.Center };
        var head = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 12, Padding = new Thickness(16, 12), BackgroundColor = Ui.Color("BrandNavy", Colors.Navy) };
        head.Add(title, 0, 0);
        head.Add(country, 1, 0);

        static VerticalStackLayout Fact(string label, string value)
        {
            var fact = Ui.Fact(label, value);
            ((Label)fact.Children[1]).FontAttributes = FontAttributes.Bold;
            return fact;
        }

        var photo = new Image { Aspect = Aspect.AspectFill };
        var frame = new Border { WidthRequest = 76, HeightRequest = 96, StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }, VerticalOptions = LayoutOptions.Start, IsVisible = false, Content = photo };
        SemanticProperties.SetDescription(photo, L.T("profile.photos.passport"));
        var facts = Ui.Lines([Fact(L.T("field.passportName"), passport.FullName), new SideBySide(Fact(L.T("trips.passport.number"), passport.Number), Fact(L.T("trips.passport.expires"), L.Date(passport.ExpiresOn)), 190)]);
        var who = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)], ColumnSpacing = 16, Padding = new Thickness(16) };
        who.Add(frame, 0, 0);
        who.Add(facts, 1, 0);

        var ends = new ContentView { Padding = new Thickness(16, 0, 16, 16), Content = Ui.Notice(null, L.T("trips.passport.expiresBefore", ("when", L.Date(passport.ExpiresOn))), "Danger") };
        var agree = new ContentView { Padding = new Thickness(10, 8, 16, 8), Content = confirm };
        var says = new Label { FontSize = 15, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
        var arrow = Icon.Line("M9,6 L15,12 L9,18");
        // An arrow points on, also from right to left.
        arrow.ScaleX = L.Direction == FlowDirection.RightToLeft ? -1 : 1;
        var change = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = 12, Padding = new Thickness(16, 0), MinimumHeightRequest = 56, BackgroundColor = Colors.Transparent };
        change.Add(Icon.Line("M5,4 L17,4 C18.1,4 19,4.9 19,6 L19,20 L7,20 C5.9,20 5,19.1 5,18 Z M9,16 C9,13.8 15,13.8 15,16 M10,10 A2,2 0 1 0 14,10 A2,2 0 1 0 10,10", "Primary"), 0, 0);
        change.Add(says, 1, 0);
        change.Add(arrow, 2, 0);
        change.Tapped(() => Shell.Current.GoToAsync(AppShell.Profile));
        var line = new BoxView { HeightRequest = 1 }.Themed(BoxView.ColorProperty, "Outline");
        var card = new Border { StrokeThickness = 1, Padding = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 }, Content = new VerticalStackLayout { Children = { head, who, ends, agree, line, change } } }.Themed(VisualElement.BackgroundColorProperty, "Surface");
        arrival.DateSelected += (_, _) => Mark();
        confirmed.CheckedChanged += (_, _) => Mark();
        Mark();
        _ = ShowPhotoAsync();
        return card;

        void Mark()
        {
            var late = arrival.Value is { } day && passport.ExpiresOn < day;
            ends.IsVisible = late;
            agree.IsVisible = !late;
            says.Text = L.T(late ? "trips.passport.update" : "trips.passport.changed");
            SemanticProperties.SetDescription(change, says.Text);
            card.Themed(Border.StrokeProperty, late ? "Danger" : confirmed.IsChecked ? "Success" : "Outline");
            agree.Themed(VisualElement.BackgroundColorProperty, confirmed.IsChecked ? "SuccessSubtle" : "Surface");
        }

        async Task ShowPhotoAsync()
        {
            if (_passport is { } document && await PassportFace.ReadAsync(_api, document) is { } face)
            {
                photo.Source = ImageSource.FromStream(() => new MemoryStream(face));
                frame.IsVisible = true;
            }
        }
    }

    /// <summary>The new selfie, with the photo of the passport's chip it is compared with; a passport without a chip has none (ADR-079).</summary>
    private async Task<(string Face, string? Portrait)?> SelfieAsync()
    {
        if (_capture.Unavailable is { } reason)
        {
            throw new IdentityCaptureException(reason);
        }

        string? portrait = null;
        if (_passport is not { WithoutChip: true })
        {
            portrait = await ChipPortrait.RecallAsync();
            if (portrait is null)
            {
                await DisplayAlertAsync(L.T("app.face.title"), L.T("app.trips.noPortrait"), L.T("app.ok"));
                return null;
            }
        }

        var face = await _capture.CaptureAsync(await _api.StartIdentityCaptureAsync(CancellationToken.None), CancellationToken.None);
        return face is null ? null : (face, portrait);
    }

    /// <summary>ADR-074: the destination's own visa, through its eVisa system, when the traveller's nationality needs one.</summary>
    private void ShowEntryRight(TripClearanceOption option)
    {
        (_entry.Parent as Layout)?.Children.Remove(_entry);
        _entry.Children.Clear();
        _entry.IsVisible = option is { EntryTypes.Count: > 0, EntryRights.Count: > 0 };
        if (option is not { EntryTypes: { Count: > 0 } types, EntryRights: { Count: > 0 } rights })
        {
            return;
        }

        _entry.Children.Add(Ui.SectionTitle(L.T("trips.entry.title", ("country", Countries.Name(option.Destination)))));
        foreach (var right in rights)
        {
            _entry.Children.Add(Right(right, types));
        }
    }

    private static VerticalStackLayout Right(TravellerEntryRight right, IReadOnlyList<EntryTypeOffer> types)
    {
        var label = types.FirstOrDefault(t => t.Code == right.TypeCode) is { } type ? L.Pick(type.Label, fallback: type.Code) : right.TypeCode;
        List<IView> rows = [Ui.TitleWithChip(label, L.T($"trips.entry.status.{right.Status}"), Ui.ToneOf(right.Status)), Ui.Note(right.Number ?? string.Empty)];
        if (right.Status == "issued")
        {
            var left = right.EntriesAllowed is { } allowed ? L.T("trips.entry.left", ("left", allowed - right.EntriesUsed), ("of", allowed)) : L.T("trips.entry.unlimited");
            rows.Add(Ui.Note(right.ValidUntil is { } until ? $"{left} · {L.T("trips.entry.until", ("when", L.EndDate(until)))}" : left));
        }

        rows.Add(Ui.Note(right.Status == "refused" ? right.Reason ?? string.Empty : string.Empty));
        return Ui.Lines(rows);
    }

    private static (FormField Field, Func<string?> Picked) EntryChoice(TripClearanceOption option, IReadOnlyList<EntryTypeOffer> types)
    {
        var options = new VerticalStackLayout { Spacing = 8 };
        var buttons = new Dictionary<string, RadioButton>();
        foreach (var type in types)
        {
            var facts = L.Join([
                type.Entries is { } entries ? L.T("trips.entry.entries", ("count", entries)) : L.T("trips.entry.unlimited"),
                L.T("trips.entry.stay", ("days", type.StayDays)),
                type.ValidDays is { } days ? L.T("trips.entry.validDays", ("days", days)) : L.T("trips.entry.untilCard"),
            ]);
            var button = buttons[type.Code] = new RadioButton { Content = $"{L.Pick(type.Label, fallback: type.Code)} · {L.Money(type.Fee, type.Currency)}", GroupName = $"entry-{option.DraftId}" };
            options.Children.Add(button);
            options.Children.Add(Ui.Note(facts));
        }

        string? Picked() => buttons.FirstOrDefault(b => b.Value.IsChecked).Key;
        var field = new FormField(null, options, required: true, () => Picked() is null ? L.T("app.rule.choose") : null);
        options.Children.Add(Ui.Note(L.T("trips.entry.noRefund")));
        return (field, Picked);
    }

    private static string? Blank(Entry entry) => string.IsNullOrWhiteSpace(entry.Text) ? null : entry.Text.Trim();
}
