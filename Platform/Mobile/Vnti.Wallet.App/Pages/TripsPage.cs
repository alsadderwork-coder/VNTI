using System.Globalization;
using System.Text.Json;
using Vnti.Wallet.Core.Texts;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// My trips (ADR-041, ADR-063, ADR-074), the same content and rules as the portal's page: clearance for a trip under a
/// granted pre-clearance, within the destination's window before departure and up to its longest stay, with a new selfie;
/// and the destination's entry right first, when the traveller's nationality needs one. The app never reads e-mail or
/// calendars.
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
    private (Guid Draft, string Type)? _toPay;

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
        if (_toPay is { } wanted && _options.FirstOrDefault(o => o.DraftId == wanted.Draft)?.EntryRights?.LastOrDefault(r => r.TypeCode == wanted.Type) is { } right && right.Status != "requested")
        {
            if (right is { Status: "payment-required", CheckoutUrl: null })
            {
                return;
            }

            _toPay = null;
            if (right is { Status: "payment-required", CheckoutUrl: { } checkout } && !IsConfirming(right))
            {
                await PayAsync(checkout);
            }
        }
    }

    private void Show(IReadOnlyList<TripView> trips, IReadOnlyList<TripClearanceOption> options)
    {
        var rights = options.SelectMany(o => o.EntryRights ?? []).ToList();
        Watch(trips.Any(t => t.Status == "checking") || rights.Any(r => r.Status is "requested" or "payment-required" or "applying"));
        var state = JsonSerializer.Serialize(new { trips, options, confirming = rights.Where(IsConfirming).Select(r => r.Id) });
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
            .. trip.DepartureAt is { } leaves ? [L.T("trips.departing", ("when", L.DateTime(leaves)))] : Array.Empty<string>(),
            L.T("trips.arriving", ("when", L.Date(trip.ArrivalDate))),
            .. trip.ApplicationNumber is { } number ? [number] : Array.Empty<string>(),
        ];
        List<IView> rows =
        [
            Ui.TitleWithChip(string.Join(" · ", title), L.T($"trips.status.{trip.Status switch { "clear" => "clear", "actionNeeded" => "actionNeeded", _ => "checking" }}"), Ui.ToneOf(trip.Status)),
            Ui.Note(string.Join(" · ", when)),
            Ui.Note(trip.StayDays is { } days ? L.T("trips.stayFor", ("days", days)) : string.Empty),
        ];
        if (trip.Status == "clear")
        {
            rows.Add(Ui.Note(L.T("trips.clearNote")));
        }
        else if (trip.Status == "actionNeeded")
        {
            IReadOnlyList<string> reasons = trip.Reasons.Count > 0 ? trip.Reasons : ["other"];
            rows.Add(Ui.Notice(null, string.Join("\n", reasons.Select(r => L.T(L.Texts.Has($"trips.reason.{r}") ? $"trips.reason.{r}" : "trips.reason.other"))), "Danger"));
        }

        rows.Add(Ui.Note(trip.CheckedAt is { } at ? L.T("trips.checkedAt", ("when", L.DateTime(at))) : string.Empty));
        rows.Add(remove);
        return Ui.Card([.. rows]);
    }

    /// <summary>Removing a trip leaves the form below it as typed.</summary>
    private async Task RedrawListAsync()
    {
        var trips = await _api.TripsAsync(CancellationToken.None);
        _list.Children.Clear();
        foreach (var trip in trips)
        {
            _list.Children.Add(Trip(trip));
        }

        _shown = null;
    }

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
        // ADR-074: trip clearance opens once the entry right is issued.
        if (option.EntryRightReady)
        {
            _form.Children.Add(TripForm(option));
        }
    }

    private Border TripForm(TripClearanceOption option)
    {
        var maxStay = option.MaxStayDays > 0 ? option.MaxStayDays : 365;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var purpose = new ChoiceBox([.. option.Purposes.Select(p => new Choice(p.Code, L.Pick(p.Label, fallback: p.Code)))], placeholder: L.T("trips.purposeChoose"));
        var mode = new ChoiceBox([.. Modes.Select(m => new Choice(m, L.T($"trips.mode.{m}")))], Modes[0]);
        var day = new DateBox(null, today, DateOnly.FromDateTime(DateTime.Now.AddHours(option.WindowHours)));
        var time = new TimePicker { Time = null, Format = "HH:mm" };
        var arrival = new DateBox(null, today, today.AddYears(1));
        var stay = new Entry { Keyboard = Keyboard.Numeric, MaxLength = 3 };
        var carrier = new Entry { MaxLength = 40 };
        var service = new Entry { MaxLength = 12, FlowDirection = FlowDirection.LeftToRight };
        var booking = new Entry { MaxLength = 12, FlowDirection = FlowDirection.LeftToRight };
        DateTimeOffset? Departure() => day.Value is { } date && time.Time is { } at ? new DateTimeOffset(DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue) + at, DateTimeKind.Local)) : null;
        var departure = new FormField(L.T("trips.departure"), new VerticalStackLayout { Spacing = 6, Children = { day, time } }, required: true, () => Departure() switch
        {
            null => L.T("app.rule.departure"),
            var leaves when leaves < DateTimeOffset.Now || leaves > DateTimeOffset.Now.AddHours(option.WindowHours) => L.T("app.rule.departureWindow", ("when", L.DateTime(DateTimeOffset.Now.AddHours(option.WindowHours)))),
            _ => null,
        });
        FormField[] fields =
        [
            FormField.Choice(L.T("trips.purpose"), purpose),
            FormField.Choice(L.T("trips.mode"), mode),
            departure,
            FormField.Date(L.T("trips.arrival"), arrival),
            FormField.Text(L.T("trips.stay"), stay, v => L.Rules.WholeNumber(v, 1, maxStay)),
            FormField.Text(L.T("trips.carrier"), carrier, required: false),
            FormField.Text(L.T("trips.service"), service, required: false),
            FormField.Text(L.T("trips.booking"), booking, required: false),
        ];
        var submit = new Button { Text = L.T("trips.submit") };
        submit.Clicked += async (_, _) => await Ui.RunAsync(this, submit, async () =>
        {
            if (!await FormField.CheckAsync(fields) || await SelfieAsync() is not { } identity)
            {
                return;
            }

            await _api.AddTripAsync(option.DraftId, mode.Value!, Blank(carrier), Blank(service), arrival.Value!.Value, Blank(booking), Departure()!.Value, purpose.Value!,
                int.Parse(stay.Text.Trim(), CultureInfo.InvariantCulture), identity.Face, identity.Portrait, CancellationToken.None);
            Ui.Toast(L.T("trips.added"));
            await LoadAgainAsync();
            await Ui.ToTopAsync(_list);
        });
        return Ui.Card([.. fields, Ui.Note(L.T("trips.identityNote")), submit, Ui.Note(L.T("trips.noAnswerNote"))]);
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
        _entry.IsVisible = option.EntryTypes is { Count: > 0 };
        if (option.EntryTypes is not { Count: > 0 } types)
        {
            return;
        }

        var rights = option.EntryRights ?? [];
        _entry.Children.Add(Ui.SectionTitle(L.T("trips.entry.title", ("country", Countries.Name(option.Destination)))));
        foreach (var right in rights)
        {
            _entry.Children.Add(Right(right, types));
        }

        if (rights.Any(r => r.Status == "applying" || IsConfirming(r)))
        {
            _entry.Children.Add(Ui.Note(L.T("trips.entry.wait")));
        }
        else if (!option.EntryRightReady)
        {
            _entry.Children.Add(EntryChoice(option, types));
        }
    }

    private VerticalStackLayout Right(TravellerEntryRight right, IReadOnlyList<EntryTypeOffer> types)
    {
        var confirming = IsConfirming(right);
        var label = types.FirstOrDefault(t => t.Code == right.TypeCode) is { } type ? L.Pick(type.Label, fallback: type.Code) : right.TypeCode;
        List<IView> rows = [Ui.TitleWithChip(label, confirming ? L.T("pay.confirming") : L.T($"trips.entry.status.{right.Status}"), Ui.ToneOf(right.Status)), Ui.Note(right.Number ?? string.Empty)];
        if (right.Status == "issued")
        {
            var left = right.EntriesAllowed is { } allowed ? L.T("trips.entry.left", ("left", allowed - right.EntriesUsed), ("of", allowed)) : L.T("trips.entry.unlimited");
            rows.Add(Ui.Note(right.ValidUntil is { } until ? $"{left} · {L.T("trips.entry.until", ("when", L.Date(until)))}" : left));
        }

        if (right is { Status: "payment-required", CheckoutUrl: { } checkout } && !confirming)
        {
            var pay = new Button { Text = L.T("trips.entry.pay") };
            pay.Clicked += async (_, _) => await Ui.RunAsync(this, pay, () => PayAsync(checkout));
            rows.Add(pay);
        }

        rows.Add(Ui.Note(right.Status == "refused" ? right.Reason ?? string.Empty : string.Empty));
        return Ui.Lines(rows);
    }

    private VerticalStackLayout EntryChoice(TripClearanceOption option, IReadOnlyList<EntryTypeOffer> types)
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
        var request = new Button { Text = L.T("trips.entry.request"), Style = Ui.Style("SecondaryButton") };
        request.Clicked += async (_, _) => await Ui.RunAsync(this, request, async () =>
        {
            if (!await FormField.CheckAsync(field) || Picked() is not { } code)
            {
                return;
            }

            await _api.RequestEntryRightAsync(option.DraftId, code, CancellationToken.None);
            // Straight to the destination's payment page when it is ready; otherwise the page shows the button.
            if (await Payments.CheckoutOfEntryRightAsync(_api, option.DraftId, code) is { } checkout)
            {
                await PayAsync(checkout);
            }
            else
            {
                _toPay = (option.DraftId, code);
                await LoadAgainAsync();
            }
        });
        return Ui.Lines([Ui.Note(L.T("trips.entry.needed")), field, request, Ui.Note(L.T("trips.entry.noRefund"))]);
    }

    private async Task PayAsync(string checkoutUrl)
    {
        _toPay = null;
        await Payments.PayAsync(this, _api, checkoutUrl);
        await LoadAgainAsync();
    }

    private static bool IsConfirming(TravellerEntryRight r) => r.Status == "payment-required" && Payments.IsConfirming(r.CheckoutUrl);

    private static string? Blank(Entry entry) => string.IsNullOrWhiteSpace(entry.Text) ? null : entry.Text.Trim();
}
