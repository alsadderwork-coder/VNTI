namespace Vnti.Wallet.App.Pages;

/// <summary>A signed-in page that loads what it shows each time the traveller comes to it, but not when a page over it closes.</summary>
public abstract class LivePage : ContentPage
{
    private IDispatcherTimer? _timer;

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!Ui.IsCovered && !Typed)
        {
            await Ui.LoadAsync(this, LoadAgainAsync);
        }
    }

    protected override void OnDisappearing()
    {
        Watch(false);
        base.OnDisappearing();
    }

    /// <summary>The traveller changed something here that is not saved: coming back to the page must not empty it.</summary>
    internal bool Typed { get; set; }

    protected abstract Task LoadAsync();

    /// <summary>Draws the page anew from what the service holds now, after a save or an action.</summary>
    protected async Task LoadAgainAsync()
    {
        await LoadAsync();
        Typed = false;
    }

    /// <summary>
    /// While something is still being worked out elsewhere (a country decides, a payment is confirmed), looks again every
    /// five seconds without the waiting screen, as the portal does.
    /// </summary>
    protected void Watch(bool pending)
    {
        if (!pending)
        {
            _timer?.Stop();
            _timer = null;
            return;
        }

        if (_timer is not null)
        {
            return;
        }

        var busy = false;
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(5);
        _timer.Tick += async (_, _) =>
        {
            if (busy || Ui.IsCovered || Typed)
            {
                return;
            }

            busy = true;
            try
            {
                await LookAgainAsync();
            }
            catch (Exception e) when (e is HomeException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                // The next look, or a pull on the page, says what is wrong.
            }
            finally
            {
                busy = false;
            }
        };
        _timer.Start();
    }

    /// <summary>One quiet look while <see cref="Watch"/> is on.</summary>
    protected virtual Task LookAgainAsync() => Task.CompletedTask;

    /// <summary>The page's content, scrolling, with a pull to load it again.</summary>
    protected View Pulled(params IView[] children)
    {
        var refresh = new RefreshView { Content = new ScrollView { Content = Ui.Stack(children) } };
        refresh.Refreshing += async (_, _) =>
        {
            await Ui.LoadAsync(this, LoadAgainAsync);
            refresh.IsRefreshing = false;
        };
        return new Grid { SafeAreaEdges = SafeAreaEdges.All, Children = { refresh, Ui.Ribbon() } };
    }
}
