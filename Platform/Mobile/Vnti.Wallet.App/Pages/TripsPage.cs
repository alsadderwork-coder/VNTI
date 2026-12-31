using System.Text.Json;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// My trips (ADR-041, ADR-098), coming and past, the same content and rules as the portal's page; a new one is asked for on
/// its own page. A trip that waits for its entry right is paid here and goes for clearance by itself (ADR-087).
/// </summary>
public sealed class TripsPage : LivePage
{
    private readonly HomeApi _api;
    private readonly IServiceProvider _services;
    private readonly VerticalStackLayout _body = new() { Spacing = 14 };
    private IReadOnlyList<TripClearanceOption> _options = [];
    private IReadOnlyList<TripView> _trips = [];
    private bool _past;
    private string? _shown;

    public TripsPage(HomeApi api, IServiceProvider services)
    {
        _api = api;
        _services = services;
        Title = L.T("nav.trips");
        Content = Pulled(_body);
    }

    /// <summary>A trip just added whose country had not opened its payment page yet: the list goes there when it is ready.</summary>
    internal static Guid? ToPay { get; set; }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    protected override async Task LoadAsync()
    {
        var trips = _api.TripsAsync(CancellationToken.None);
        var options = _api.TripOptionsAsync(CancellationToken.None);
        await Task.WhenAll(trips, options);
        _shown = null;
        Show(await trips, await options);
    }

    protected override async Task LookAgainAsync()
    {
        Show(await _api.TripsAsync(CancellationToken.None, quiet: true), await _api.TripOptionsAsync(CancellationToken.None, quiet: true));
        if (ToPay is { } wanted && _trips.FirstOrDefault(t => t.Id == wanted) is var trip && trip is not { Status: "waitingEntryRight", EntryRight: { Status: "requested" } or { Status: "payment-required", CheckoutUrl: null } })
        {
            ToPay = null;
            if (Payments.EntryRightDue(trip) is { } checkout && !IsConfirming(trip!.EntryRight!))
            {
                await PayAsync(checkout);
            }
        }
    }

    private void Show(IReadOnlyList<TripView> trips, IReadOnlyList<TripClearanceOption> options)
    {
        _trips = trips;
        _options = options;
        Watch(trips.Any(t => (t.Status == "checking" && !Unanswered(t)) || t.Status == "waitingEntryRight"));
        var state = JsonSerializer.Serialize(new { trips, options, Today, confirming = trips.Select(t => t.EntryRight).OfType<TravellerEntryRight>().Where(IsConfirming).Select(r => r.Id) });
        if (state != _shown)
        {
            _shown = state;
            Draw();
        }
    }

    private void Draw()
    {
        var add = Ui.Pressed(new Button { Text = L.T("trips.new") }, () => Navigation.PushAsync(new NewTripPage(_services)));
        List<IView> views = [Ui.Heading(L.T("trips.title"))];
        if (_trips.Count == 0)
        {
            views.Add(Ui.Empty(L.T("trips.empty"), add));
        }
        else
        {
            var (upcoming, past) = ApplicationRules.SortTrips(_trips, Today);
            views.AddRange([add, Tabs(), .. (_past ? past : upcoming).Select(Trip)]);
            if ((_past ? past : upcoming).Count == 0)
            {
                var none = Ui.Note(L.T(_past ? "trips.nonePast" : "trips.noneUpcoming"));
                none.HorizontalTextAlignment = TextAlignment.Center;
                views.Add(none);
            }
        }

        _body.Children.Clear();
        foreach (var view in views)
        {
            _body.Children.Add(view);
        }
    }

    /// <summary>The coming trips or the past ones.</summary>
    private Grid Tabs()
    {
        var tabs = new Grid { ColumnSpacing = 8, ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)] };
        Add("trips.upcoming", false);
        Add("trips.past", true);
        return tabs;

        void Add(string text, bool past)
        {
            var tab = new Button { Text = L.T(text), Style = past == _past ? null : Ui.Style("SecondaryButton") };
            if (past == _past)
            {
                SemanticProperties.SetDescription(tab, L.T("app.a11y.chosen", ("label", tab.Text)));
            }

            tab.Clicked += (_, _) =>
            {
                _past = past;
                Draw();
            };
            tabs.Add(tab, past ? 1 : 0, 0);
        }
    }

    private Border Trip(TripView trip)
    {
        var right = trip.Status == "waitingEntryRight" ? trip.EntryRight : null;
        var confirming = right is not null && IsConfirming(right);
        var due = right is { Status: "payment-required" } && !confirming;
        var (status, tone) = trip.Status switch
        {
            "cancelled" => ("trips.status.cancelled", "Muted"),
            "clear" => ("trips.status.clear", "Success"),
            "actionNeeded" => ("trips.status.actionNeeded", "Danger"),
            "waitingEntryRight" => (confirming ? "pay.confirming" : due ? "trips.status.paymentDue" : "trips.status.waitingEntryRight", due ? "Warning" : "Chip"),
            _ => (Unanswered(trip) ? "trips.status.noAnswer" : "trips.status.checking", "Chip"),
        };
        var when = L.Days(trip.ArrivalDate, trip.ArrivalDate.AddDays(trip.StayDays ?? 0));
        var purpose = _options.FirstOrDefault(o => o.DraftId == trip.DraftId)?.Purposes.FirstOrDefault(p => p.Code == trip.Purpose) is { } known ? L.Pick(known.Label, fallback: known.Code) : null;
        var facts = Ui.Lines([
            new Label { Text = when, FontSize = 16, FontAttributes = FontAttributes.Bold },
            Ui.Note(L.Join(new[] { trip.StayDays is { } days ? L.N("trips.days", days) : null, purpose, trip.ServiceNumber }.OfType<string>())),
        ]);
        List<IView> rows = [Ui.TitleWithChip(Countries.Name(trip.Destination), L.T(status), tone)];
        // A past trip stays as it was.
        rows.Add(_past ? facts : Ui.TitleWithIcon(facts, Icon.Delete(this, L.T("trips.cancel"), async () =>
        {
            if (await DisplayAlertAsync(L.T("trips.cancel.title"), L.Join([Countries.Name(trip.Destination), when]), L.T("trips.cancel"), L.T("trips.cancel.keep")))
            {
                await _api.RemoveTripAsync(trip.Id, CancellationToken.None);
                Ui.Toast(L.T("trips.removed"));
                await LoadAgainAsync();
            }
        })));
        if (trip.Status == "actionNeeded")
        {
            IReadOnlyList<string> reasons = trip.Reasons.Count > 0 ? trip.Reasons : ["other"];
            rows.Add(Ui.Notice(null, string.Join("\n", reasons.Select(r => L.T(L.Texts.Has($"trips.reason.{r}") ? $"trips.reason.{r}" : "trips.reason.other"))), "Danger"));
        }
        else if (due && Payments.EntryRightDue(trip) is { } checkout)
        {
            var pay = new Button { Text = L.T("trips.entry.pay") };
            pay.Clicked += async (_, _) => await Ui.RunAsync(this, pay, () => PayAsync(checkout));
            rows.Add(pay);
            rows.Add(Ui.Note(L.T("trips.entry.noRefund")));
        }
        else if (right is { Status: not "requested" })
        {
            rows.Add(Ui.Note(L.T("trips.entry.wait")));
        }

        return Ui.Card([.. rows]);
    }

    private static bool Unanswered(TripView trip) => ApplicationRules.Unanswered(trip, Today);

    private async Task PayAsync(string checkoutUrl)
    {
        ToPay = null;
        await Payments.PayAsync(this, _api, checkoutUrl);
        await LoadAgainAsync();
        await Ui.ToTopAsync(_body);
    }

    private static bool IsConfirming(TravellerEntryRight r) => r.Status == "payment-required" && Payments.IsConfirming(r.CheckoutUrl);
}
