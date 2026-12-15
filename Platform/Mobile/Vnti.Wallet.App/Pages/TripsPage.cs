using Vnti.Wallet.App.Services;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// My trips (ADR-041): the traveller adds a trip they booked and the destination checks, before travel, that the
/// authorisation is valid for it. The app never reads e-mail or calendars; the traveller types the trip in.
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
    };

    private readonly HomeApi _home;
    private readonly VerticalStackLayout _list = new() { Spacing = 12 };
    private readonly Picker _application = new() { Title = "Authorisation" };
    private readonly Picker _mode = new() { Title = "Travelling by", ItemsSource = new List<string> { "Air", "Sea", "Land" }, SelectedIndex = 0 };
    private readonly DatePicker _arrival = new() { MinimumDate = DateTime.Today, MaximumDate = DateTime.Today.AddDays(365), Date = DateTime.Today.AddDays(7) };
    private readonly Entry _carrier = Ui.Field("Airline or operator (optional)");
    private readonly Entry _service = Ui.Field("Flight or sailing number (optional)");
    private readonly Entry _booking = Ui.Field("Booking reference (optional, stays with your home service)");
    private List<DraftView> _granted = [];

    public TripsPage(HomeApi home)
    {
        _home = home;
        Title = "My trips";
        var add = new Button { Text = "Check this trip" };
        add.Clicked += async (_, _) => await Ui.RunAsync(this, add, AddAsync);
        var form = Ui.Card(
            new Label { Text = "Add a trip", FontAttributes = FontAttributes.Bold },
            _application,
            _mode,
            new Label { Text = "Arrival date" },
            _arrival,
            _carrier,
            _service,
            _booking,
            add,
            Ui.Note("The destination checks its own record and may ask your home country to re-confirm your passport and verification. The answer is not a guarantee of entry."));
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
            await Ui.RunAsync(this, null, RefreshAsync);
            refresh.IsRefreshing = false;
        };
        Content = refresh;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Ui.RunAsync(this, null, RefreshAsync);
    }

    private async Task RefreshAsync()
    {
        var trips = await _home.TripsAsync(CancellationToken.None);
        _granted = (await _home.ApplicationsAsync(CancellationToken.None)).Where(d => d.Status == "Granted").ToList();
        _application.ItemsSource = _granted.Select(d => $"{d.Destination} · {d.ApplicationNumber ?? d.ProductCode}").ToList();
        _application.SelectedIndex = _granted.Count > 0 ? 0 : -1;

        _list.Children.Clear();
        if (trips.Count == 0)
        {
            _list.Children.Add(Ui.Note(_granted.Count == 0 ? "You need a granted authorisation before you can add a trip." : "No trips yet. Add your next flight or sailing below."));
        }

        foreach (var trip in trips)
        {
            var remove = new Button { Text = "Remove", BackgroundColor = Colors.Transparent, TextColor = Colors.DarkRed, HorizontalOptions = LayoutOptions.End };
            remove.Clicked += async (_, _) => await Ui.RunAsync(this, remove, async () =>
            {
                await _home.RemoveTripAsync(trip.Id, CancellationToken.None);
                await RefreshAsync();
            });
            var card = Ui.Card(
                new Label { Text = $"{trip.Destination}{(trip.ServiceNumber is { } s ? $" · {s}" : string.Empty)}{(trip.Carrier is { } c ? $" · {c}" : string.Empty)}", FontAttributes = FontAttributes.Bold },
                Ui.Note($"Arriving {trip.ArrivalDate:d MMM yyyy} by {trip.Mode}"),
                new Label { Text = Describe(trip), TextColor = trip.Status == "clear" ? Colors.DarkGreen : trip.Status == "actionNeeded" ? Colors.DarkRed : Colors.Gray },
                remove);
            _list.Children.Add(card);
        }
    }

    private async Task AddAsync()
    {
        if (_application.SelectedIndex < 0 || _application.SelectedIndex >= _granted.Count)
        {
            await DisplayAlertAsync("My trips", "You need a granted authorisation before you can add a trip.", "OK");
            return;
        }

        var draft = _granted[_application.SelectedIndex];
        await _home.AddTripAsync(
            draft.Id,
            Modes[Math.Max(0, _mode.SelectedIndex)],
            Blank(_carrier.Text),
            Blank(_service.Text),
            DateOnly.FromDateTime(_arrival.Date ?? DateTime.Today),
            Blank(_booking.Text),
            CancellationToken.None);
        _carrier.Text = _service.Text = _booking.Text = string.Empty;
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
