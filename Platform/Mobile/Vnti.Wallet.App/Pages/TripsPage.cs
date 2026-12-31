using System.Globalization;
using System.Text.Json;
using Vnti.Wallet.Core.Texts;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// My trips (ADR-041, ADR-063, ADR-074), the same content and rules as the portal's page: clearance for a trip under a
/// granted pre-clearance, within the destination's window before departure and up to its longest stay. ADR-087: the trip's
/// details, then the identity check with a new selfie, and only then the payment, when the traveller's nationality needs
/// an entry right; that trip waits and goes for clearance by itself. The app never reads e-mail or calendars.
/// </summary>
public sealed class TripsPage : LivePage
{
    private static readonly string[] Modes = ["air", "sea", "land"];
    private readonly HomeApi _api;
    private readonly IIdentityCapture _capture;
    private readonly VerticalStackLayout _list = new() { Spacing = 14 };
    private readonly VerticalStackLayout _entry = new() { Spacing = 10 };
    private readonly VerticalStackLayout _form = new() { Spacing = 14 };
    private IReadOnlyList<TripClearanceOption> _options = [];
    private DocumentView? _passport;
    private Guid? _chosen;
    private string? _shown;
    private IReadOnlyList<TripView> _trips = [];
    private Guid? _toPay;

    public TripsPage(HomeApi api, IIdentityCapture capture)
    {
        _api = api;
        _capture = capture;
        Title = L.T("nav.trips");
        Content = Pulled(Ui.Hero(L.T("trips.title"), null, L.T("trips.lead")), _list, _form);
    }

    private TripClearanceOption? Option => _options.FirstOrDefault(o => o.DraftId == _chosen) ?? (_options.Count > 0 ? _options[0] : null);

    protected override async Task LoadAsync()
    {
        var trips = _api.TripsAsync(CancellationToken.None);
        var options = _api.TripOptionsAsync(CancellationToken.None);
        var profile = _api.ProfileAsync(CancellationToken.None);
        await Task.WhenAll(trips, options, profile);
        _passport = ApplicationRules.Passport(await profile);
        _shown = null;
        Show(await trips, await options);
    }

    protected override async Task LookAgainAsync()
    {
        Show(await _api.TripsAsync(CancellationToken.None, quiet: true), await _api.TripOptionsAsync(CancellationToken.None, quiet: true));
        // The country was slow to open its payment page: go there when it is ready, as after sending an application.
        if (_toPay is { } wanted && _trips.FirstOrDefault(t => t.Id == wanted) is var trip && trip is not { Status: "waitingEntryRight", EntryRight: { Status: "requested" } or { Status: "payment-required", CheckoutUrl: null } })
        {
            _toPay = null;
            if (Payments.EntryRightDue(trip) is { } checkout && !IsConfirming(trip!.EntryRight!))
            {
                await PayAsync(checkout);
            }
        }
    }

    private void Show(IReadOnlyList<TripView> trips, IReadOnlyList<TripClearanceOption> options)
    {
        _trips = trips;
        Watch(trips.Any(t => (t.Status == "checking" && !Unanswered(t)) || t.Status == "waitingEntryRight"));
        var state = JsonSerializer.Serialize(new { trips, options, confirming = trips.Select(t => t.EntryRight).OfType<TravellerEntryRight>().Where(IsConfirming).Select(r => r.Id) });
        if (state == _shown)
        {
            return;
        }

        _shown = state;
        _options = options;
        _list.Children.Clear();
        foreach (var trip in trips)
        {
            _list.Children.Add(Trip(trip));
        }

        if (trips.Count == 0)
        {
            _list.Children.Add(Ui.Empty($"{L.T("trips.empty")}\n{L.T("trips.emptyHint")}"));
        }

        ShowForm();
    }

    private Border Trip(TripView trip)
    {
        var remove = new Button { Text = L.T("trips.remove"), Style = Ui.Style("DangerButton"), HorizontalOptions = LayoutOptions.End };
        remove.Clicked += async (_, _) => await Ui.RunAsync(this, remove, async () =>
        {
            await _api.RemoveTripAsync(trip.Id, CancellationToken.None);
            Ui.Toast(L.T("trips.removed"));
            await RedrawListAsync();
        });
        string[] title = [Countries.Name(trip.Destination), .. new[] { trip.ServiceNumber, trip.Carrier }.OfType<string>()];
        string[] when =
        [
            .. trip.DepartureDate is { } leaves ? [L.T("trips.departing", ("when", L.Date(leaves)))] : Array.Empty<string>(),
            L.T("trips.arriving", ("when", L.Date(trip.ArrivalDate))),
            .. trip.ApplicationNumber is { } number ? [number] : Array.Empty<string>(),
        ];
        List<IView> rows =
        [
            Ui.TitleWithChip(string.Join(" · ", title), L.T($"trips.status.{trip.Status switch { "clear" or "actionNeeded" or "waitingEntryRight" => trip.Status, _ => Unanswered(trip) ? "noAnswer" : "checking" }}"), Ui.ToneOf(trip.Status)),
            Ui.Note(string.Join(" · ", when)),
            Ui.Note(trip.StayDays is { } days ? L.T("trips.stayFor", ("days", days)) : string.Empty),
        ];
        if (trip.Status == "clear")
        {
            rows.Add(Ui.Note(L.T("trips.clearNote")));
        }
        else if (Unanswered(trip))
        {
            rows.Add(Ui.Note(L.T("trips.noAnswerNote")));
        }
        else if (trip.Status == "actionNeeded")
        {
            IReadOnlyList<string> reasons = trip.Reasons.Count > 0 ? trip.Reasons : ["other"];
            rows.Add(Ui.Notice(null, string.Join("\n", reasons.Select(r => L.T(L.Texts.Has($"trips.reason.{r}") ? $"trips.reason.{r}" : "trips.reason.other"))), "Danger"));
        }
        else if (trip is { Status: "waitingEntryRight", EntryRight: { } right })
        {
            rows.AddRange(Waiting(trip, right));
        }

        rows.Add(Ui.Note(trip.CheckedAt is { } at ? L.T("trips.checkedAt", ("when", L.DateTime(at))) : string.Empty));
        rows.Add(remove);
        return Ui.Card([.. rows]);
    }

    /// <summary>ADR-087: the identity check passed; the entry right is paid here, and the trip goes for clearance by itself.</summary>
    private IEnumerable<IView> Waiting(TripView trip, TravellerEntryRight right)
    {
        var confirming = IsConfirming(right);
        var type = _options.FirstOrDefault(o => o.DraftId == trip.DraftId)?.EntryTypes?.FirstOrDefault(t => t.Code == right.TypeCode);
        yield return Ui.Row(type is null ? right.TypeCode : L.Pick(type.Label, fallback: type.Code), confirming ? L.T("pay.confirming") : L.T($"trips.entry.status.{right.Status}"));
        if (Payments.EntryRightDue(trip) is { } checkout && !confirming)
        {
            var pay = new Button { Text = L.T("trips.entry.pay") };
            pay.Clicked += async (_, _) => await Ui.RunAsync(this, pay, () => PayAsync(checkout));
            yield return Ui.Note(L.T("trips.waiting.pay"));
            yield return pay;
            yield return Ui.Note(L.T("trips.entry.noRefund"));
        }
        else if (right.Status != "requested")
        {
            yield return Ui.Note(L.T("trips.entry.wait"));
        }
    }

    /// <summary>Removing a trip leaves the form below it as typed, except when that trip was what closed the form.</summary>
    private async Task RedrawListAsync()
    {
        var waited = _trips.Any(IsWaitingHere);
        var trips = _trips = await _api.TripsAsync(CancellationToken.None);
        _list.Children.Clear();
        foreach (var trip in trips)
        {
            _list.Children.Add(Trip(trip));
        }

        _shown = null;
        if (waited && !trips.Any(IsWaitingHere))
        {
            ShowForm();
        }
    }

    private static bool Unanswered(TripView trip) => ApplicationRules.Unanswered(trip, DateOnly.FromDateTime(DateTime.Today));

    private bool IsWaitingHere(TripView trip) => trip.Status == "waitingEntryRight" && trip.DraftId == Option?.DraftId;

    private void ShowForm()
    {
        _form.Children.Clear();
        if (Option is not { } option)
        {
            _form.Children.Add(Ui.Card(Ui.SectionTitle(L.T("trips.add")), Ui.Note(L.T("trips.noGranted"))));
            return;
        }

        var application = new ChoiceBox([.. _options.Select(o => new Choice(o.DraftId.ToString(), $"{Countries.Name(o.Destination)} · {o.ApplicationNumber}"))], option.DraftId.ToString());
        application.Changed += (_, _) =>
        {
            // The form follows the chosen authorisation: its destination's purposes, window, longest stay and entry right.
            _chosen = Guid.TryParse(application.Value, out var id) ? id : null;
            ShowForm();
        };
        var window = option.WindowHours % 24 == 0 ? L.T("trips.windowDays", ("count", option.WindowHours / 24)) : L.T("trips.windowHours", ("count", option.WindowHours));
        ShowEntryRight(option);
        _form.Children.Add(Ui.Card(
            Ui.SectionTitle(L.T("trips.add")),
            Ui.Note(L.T("trips.window", ("window", window))),
            FormField.Choice(L.T("trips.application"), application),
            _entry));
        if (option.Passport is { Replaced: true })
        {
            _form.Children.Add(Ui.Notice(null, L.T("trips.passport.replaced"), "Danger"));
            _form.Children.Add(Ui.Pressed(new Button { Text = L.T("trips.passport.toApplications") }, () => Shell.Current.GoToAsync(AppShell.Applications)));
            return;
        }

        // One trip at a time waits for the entry right of a country.
        _form.Children.Add(_trips.Any(IsWaitingHere) ? Ui.Notice(null, L.T("trips.waiting.other")) : TripForm(option));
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
                // Straight to the country's payment page when it is ready; otherwise the page looks again and goes there.
                if (await Payments.CheckoutOfEntryRightAsync(_api, trip.Id) is { } checkout)
                {
                    await PayAsync(checkout);
                    return;
                }

                _toPay = trip.Id;
            }
            else
            {
                Ui.Toast(L.T("trips.added"));
            }

            await LoadAgainAsync();
            await Ui.ToTopAsync(_list);
        });
        IView[] entryRight = entryField is null ? [] : [Ui.SectionTitle(L.T("trips.entry.title", ("country", Countries.Name(option.Destination)))), Ui.Note(L.T("trips.entry.needed"))];
        IView[] passport = option.Passport is { } with ? [Passport(with, arrival, confirmed, confirm)] : [];
        return Ui.Card([.. entryRight, .. entryField is null ? Array.Empty<IView>() : [entryField], new SideBySide(purposes, modes), new SideBySide(departure, arriving), .. rest, .. passport, Ui.Note(L.T("trips.identityNote")), submit, Ui.Note(L.T("trips.noAnswerNote"))]);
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
        var change = Ui.Link(string.Empty, () => Shell.Current.GoToAsync(AppShell.Profile));
        change.HorizontalOptions = LayoutOptions.Start;
        var card = new Border { StrokeThickness = 1, Padding = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 }, Content = new VerticalStackLayout { Children = { head, who, ends, agree, change } } }.Themed(VisualElement.BackgroundColorProperty, "Surface");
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
            change.Text = L.T(late ? "trips.passport.update" : "trips.passport.changed");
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
            rows.Add(Ui.Note(right.ValidUntil is { } until ? $"{left} · {L.T("trips.entry.until", ("when", L.Date(until)))}" : left));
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

    private async Task PayAsync(string checkoutUrl)
    {
        _toPay = null;
        await Payments.PayAsync(this, _api, checkoutUrl);
        await LoadAgainAsync();
        await Ui.ToTopAsync(_list);
    }

    private static bool IsConfirming(TravellerEntryRight r) => r.Status == "payment-required" && Payments.IsConfirming(r.CheckoutUrl);

    private static string? Blank(Entry entry) => string.IsNullOrWhiteSpace(entry.Text) ? null : entry.Text.Trim();
}
