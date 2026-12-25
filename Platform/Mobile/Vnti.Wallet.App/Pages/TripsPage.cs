using Vnti.Wallet.App.Services;
using Vnti.Wallet.Core.Forms;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// My trips (ADR-041): the traveller adds a trip they booked and the destination checks, before travel, that the
/// authorisation is valid for it. The app never reads e-mail or calendars; the traveller types the trip in. ADR-063
/// (walkthrough item 14): this is "Get clearance": it opens the destination's window before departure, asks the purpose
/// from the destination's list and the length of stay, and takes a new selfie for the home country's identity re-check.
/// </summary>
public sealed class TripsPage : ContentPage
{
    private static readonly string[] Modes = ["air", "sea", "land"];

    private static readonly Dictionary<string, string> Reasons = new(StringComparer.Ordinal)
    {
        ["not-authorised"] = "There is no active authorisation for this destination.",
        ["requires-relink"] = "Link your new passport to this authorisation.",
        ["not-yet-valid"] = "Your authorisation is not valid yet on the arrival date.",
        ["expires-before-arrival"] = "Your authorisation expires before the arrival date. Renew it.",
        ["entries-used"] = "Every entry your authorisation allows has been used.",
        ["profile-not-active"] = "Your profile needs attention.",
        ["document-replaced"] = "The passport of this authorisation was replaced or cancelled.",
        ["document-expired"] = "The passport of this authorisation expires before the arrival date.",
        ["identity-evidence-expired"] = "Verify your identity again from your profile.",
        ["card-cancelled"] = "Your travel card was cancelled.",
        ["issuer-unavailable"] = "Your home country could not confirm your record in time. Try again later.",
        ["issuer-failed"] = "Your home country could not confirm your record.",
        ["issuer-review"] = "Your home country flagged something in your record.",
        ["assessment-not-satisfied"] = "The destination needs to review your authorisation before you travel.",
        ["check-not-passed"] = "A destination check needs review before you travel.",
        ["check-unavailable"] = "The destination could not complete its check. Try again later.",
        ["stay-too-long"] = "The stay is longer than this destination allows for one visit.",
        ["officer-action-needed"] = "An officer asked you to contact the destination before you travel. Your pre-clearance stays valid.",
    };

    private readonly HomeApi _home;
    private readonly IIdentityCapture _capture;
    private readonly VerticalStackLayout _list = new() { Spacing = 12 };
    private readonly Picker _application = new() { Title = "Select" };
    private readonly Picker _purpose = new() { Title = "Select" };
    private readonly DatePicker _departureDate = new() { MinimumDate = DateTime.Today, MaximumDate = DateTime.Today.AddDays(7), Date = DateTime.Today };
    private readonly TimePicker _departureTime = new() { Time = new TimeSpan(Math.Min(DateTime.Now.Hour + 1, 23), 0, 0) };
    private readonly Entry _stay = new();
    private readonly Label _window = Ui.Note(string.Empty);
    private readonly Picker _mode = new() { Title = "Select", ItemsSource = new List<string> { "Air", "Sea", "Land" }, SelectedIndex = 0 };
    private readonly DatePicker _arrival = new() { MinimumDate = DateTime.Today, MaximumDate = DateTime.Today.AddDays(365), Date = DateTime.Today.AddDays(7) };
    private readonly Entry _carrier = new();
    private readonly Entry _service = new();
    private readonly Entry _booking = new();
    private readonly FormField[] _fields;
    private List<TripClearanceOption> _granted = [];

    public TripsPage(HomeApi home, IIdentityCapture capture)
    {
        _home = home;
        _capture = capture;
        Title = "My trips";
        _stay.Keyboard = Keyboard.Numeric;
        _application.SelectedIndexChanged += (_, _) => ShowOption();
        var add = new Button { Text = "Take a selfie and get clearance" };
        add.Clicked += async (_, _) => await Ui.RunAsync(this, add, AddAsync);
        _fields =
        [
            new FormField("Authorisation", new VerticalStackLayout { Children = { _application, _window } }, required: true, () => _application.SelectedIndex < 0 || _application.SelectedIndex >= _granted.Count ? "You need a granted pre-clearance before you can ask for trip clearance." : null),
            FormField.Choice("Purpose of travel", _purpose, "Select the purpose of travel."),
            FormField.Choice("Travelling by", _mode, "Select how you travel."),
            new FormField("Departure (your local time)", new VerticalStackLayout { Children = { _departureDate, _departureTime } }, required: true, () => _departureDate.Date is null || _departureTime.Time is null ? "Select the date and time of departure." : null),
            new FormField("Arrival date", _arrival, required: true, () => _arrival.Date is null ? "Select the arrival date." : null),
            FormField.Text("Length of stay (days)", _stay, v => FieldRules.WholeNumber(v, 1, "Enter the length of stay in days.")),
            FormField.Text("Airline or operator", _carrier, required: false),
            FormField.Text("Flight or sailing number", _service, required: false),
            FormField.Text("Booking reference", _booking, required: false, hint: "Stays with your home service."),
        ];
        var form = Ui.Card(
        [
            Ui.SectionTitle("Get clearance"),
            .. _fields,
            add,
            Ui.Note("Your home country's identity provider checks the new selfie and compares it with the photo from your passport chip. If it matches, the selfie goes to the destination with your trip; if not, nothing is sent. If the destination does not answer before you travel, you are processed at the border as usual. The answer is not a guarantee of entry."),
        ]);
        var refresh = new RefreshView
        {
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Padding = 20,
                    Spacing = 16,
                    Children = { Ui.Heading("My trips"), Ui.Note("VNTI never reads your e-mail or calendar."), _list, form },
                },
            },
        };
        refresh.Refreshing += async (_, _) =>
        {
            await Ui.LoadAsync(this, RefreshAsync);
            refresh.IsRefreshing = false;
        };
        Content = new Grid { SafeAreaEdges = SafeAreaEdges.All, Children = { refresh } };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Ui.LoadAsync(this, RefreshAsync);
    }

    private async Task RefreshAsync()
    {
        var trips = await _home.TripsAsync(CancellationToken.None);
        _granted = await _home.TripOptionsAsync(CancellationToken.None);
        _application.ItemsSource = _granted.Select(d => $"{Countries.Name(d.Destination)} · {d.ApplicationNumber}").ToList();
        _application.SelectedIndex = _granted.Count > 0 ? 0 : -1;
        ShowOption();

        _list.Children.Clear();
        if (trips.Count == 0)
        {
            _list.Children.Add(Ui.Empty(_granted.Count == 0 ? "You need a granted pre-clearance before you can ask for trip clearance." : "No trips yet. Before your next trip, ask for clearance below."));
        }

        foreach (var trip in trips)
        {
            var remove = new Button { Text = "Remove", Style = Ui.Style("DangerButton"), HorizontalOptions = LayoutOptions.End };
            remove.Clicked += async (_, _) => await Ui.RunAsync(this, remove, async () =>
            {
                await _home.RemoveTripAsync(trip.Id, CancellationToken.None);
                await RefreshAsync();
            });
            var card = Ui.Card(
                Ui.TitleWithChip(Countries.Name(trip.Destination), trip.Status switch { "clear" => "Clear", "actionNeeded" => "Action needed", _ => "Checking" }, Ui.ToneOf(trip.Status)),
                Ui.Note($"{(trip.DepartureAt is { } leaves ? $"Departing {leaves.ToLocalTime():d MMM HH:mm} · " : string.Empty)}Arriving {trip.ArrivalDate:d MMM yyyy} by {trip.Mode}{(trip.ServiceNumber is { } s ? $" · {s}" : string.Empty)}{(trip.Carrier is { } c ? $" · {c}" : string.Empty)}"),
                new Label { Text = Describe(trip) },
                remove);
            _list.Children.Add(card);
        }
    }

    private void ShowOption()
    {
        var option = _application.SelectedIndex >= 0 && _application.SelectedIndex < _granted.Count ? _granted[_application.SelectedIndex] : null;
        var language = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        _purpose.ItemsSource = option?.Purposes.Select(p => p.Label.GetValueOrDefault(language) ?? p.Label.GetValueOrDefault("en") ?? p.Code).ToList() ?? [];
        _purpose.SelectedIndex = -1;
        _window.Text = option is null ? string.Empty : option.WindowHours % 24 == 0 ? $"Your departure must be within {option.WindowHours / 24} days from now." : $"Your departure must be within {option.WindowHours} hours from now.";
        _departureDate.MaximumDate = DateTime.Now.AddHours(option?.WindowHours ?? 168).Date;
    }

    private async Task AddAsync()
    {
        if (!await FormField.CheckAsync(_fields))
        {
            return;
        }

        var option = _granted[_application.SelectedIndex];
        var stay = int.Parse(_stay.Text.Trim(), System.Globalization.CultureInfo.InvariantCulture);

        if (_capture.Unavailable is { } reason)
        {
            await DisplayAlertAsync("My trips", reason, "OK");
            return;
        }

        if (await ChipPortrait.RecallAsync() is not { } portrait)
        {
            await DisplayAlertAsync("My trips", "This phone does not hold the photo from your passport chip. Verify your identity once in your profile, then ask for clearance.", "OK");
            return;
        }

        var face = await _capture.CaptureAsync(await _home.StartIdentityCaptureAsync(CancellationToken.None), CancellationToken.None);
        if (face is null)
        {
            await DisplayAlertAsync("My trips", "A new selfie is needed to get clearance.", "OK");
            return;
        }

        var departure = new DateTimeOffset((_departureDate.Date ?? DateTime.Today).Date + (_departureTime.Time ?? TimeSpan.Zero), TimeZoneInfo.Local.GetUtcOffset(DateTime.Now));
        await _home.AddTripAsync(
            option.DraftId,
            Modes[Math.Max(0, _mode.SelectedIndex)],
            Blank(_carrier.Text),
            Blank(_service.Text),
            DateOnly.FromDateTime(_arrival.Date ?? DateTime.Today),
            Blank(_booking.Text),
            departure,
            option.Purposes[_purpose.SelectedIndex].Code,
            stay,
            face,
            portrait,
            CancellationToken.None);
        _carrier.Text = _service.Text = _booking.Text = _stay.Text = string.Empty;
        await RefreshAsync();
    }

    internal static string Describe(TripView trip) => trip.Status switch
    {
        "clear" => "Your authorisation is valid for this trip. Not a guarantee of entry: the border officer decides on arrival.",
        "actionNeeded" => "Action needed: " + string.Join(" ", (trip.Reasons.Count == 0 ? ["other"] : trip.Reasons).Select(r => Reasons.GetValueOrDefault(r, "The destination asked you to act before travelling."))),
        _ => "The destination is checking this trip. Pull down to refresh.",
    };

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
