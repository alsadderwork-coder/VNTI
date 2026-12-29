using System.Diagnostics;
#if ANDROID
using Android.Views;
using Microsoft.Maui.Platform;
using TextAlignment = Microsoft.Maui.TextAlignment;
#endif

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The waiting screen (ADR-078, as on the web: ADR-077 decision 7). While a request the traveller waits for runs, it covers
/// the whole window, tabs and title bar included, and takes every press and the Back key. It blocks at once, is seen after
/// 150 ms and then stays at least 600 ms. BusyHandler starts it for each service call, so a question the app asks between
/// two calls (which country decides first, allow the camera) is never covered.
/// </summary>
internal static class Busy
{
    private const int Appear = 150;
    private const int Stay = 600;
    private const int Bridge = 120;
    private const int Long = 8000;
    private static int _running;
#if ANDROID
    private static Screen? _screen;
#endif

    /// <summary>What the traveller waits for, when "One moment, please" says too little; set only around the calls it names.</summary>
    public static string? Doing { get; set; }

    /// <summary>Covers the app until the result is disposed. Safe from any thread.</summary>
    public static IDisposable Start()
    {
        Interlocked.Increment(ref _running);
        MainThread.BeginInvokeOnMainThread(Show);
        return new Work();
    }

    private static void Show()
    {
#if ANDROID
        if (Volatile.Read(ref _running) > 0 && _screen is null)
        {
            _screen = Screen.Open();
        }
#endif
    }

    private static async void Hide()
    {
#if ANDROID
        // Two calls in a row are one wait: do not flash between them.
        await Task.Delay(Bridge);
        if (_screen is not { } screen || Volatile.Read(ref _running) > 0)
        {
            return;
        }

        var seen = screen.Age - Appear;
        if (seen is > 0 and < Stay)
        {
            await Task.Delay((int)(Stay - seen));
        }

        if (Volatile.Read(ref _running) == 0 && ReferenceEquals(_screen, screen))
        {
            _screen = null;
            screen.Close();
        }
#else
        // iOS is not delivered yet (O16); there the pressed button stays disabled, as before.
        await Task.CompletedTask;
#endif
    }

    private sealed class Work : IDisposable
    {
        private int _ended;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _ended, 1) == 0)
            {
                Interlocked.Decrement(ref _running);
                MainThread.BeginInvokeOnMainThread(Hide);
            }
        }
    }

#if ANDROID
    /// <summary>A dialog window of its own above the activity: nothing below it gets a press or a key.</summary>
    private sealed class Screen
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Android.App.Dialog _dialog;
        private readonly Microsoft.Maui.Controls.View _view;
        private readonly IDispatcherTimer _timer;

        private Screen(Android.App.Dialog dialog, Microsoft.Maui.Controls.View view, IDispatcherTimer timer)
        {
            _dialog = dialog;
            _view = view;
            _timer = timer;
        }

        public double Age => _clock.Elapsed.TotalMilliseconds;

        public static Screen? Open()
        {
            // Always over the app's own activity, never over the current one: right after the face check that is still the
            // provider's closing camera screen, which would take this screen with it.
            if (Application.Current is not { Windows: [{ Handler: { MauiContext: { } context, PlatformView: Android.App.Activity activity } }, ..] } app
                || activity.IsFinishing || activity.IsDestroyed)
            {
                return null;
            }

            var mark = new BrandMark(104, tile: true);
            var title = new Label { Text = Doing ?? L.T("ui.busy.title"), FontSize = 18, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 10, 0, 0), TextColor = Ui.Color("OnSurface", Colors.Black) };
            var body = new Label { Text = L.T("app.busy.body"), FontSize = 14, HorizontalTextAlignment = TextAlignment.Center, TextColor = Ui.Color("Muted", Colors.Gray) };
            var card = new Border
            {
                BackgroundColor = Ui.Color("Surface", Colors.White),
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 24 },
                Padding = new Thickness(28, 32),
                WidthRequest = 300,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Content = new VerticalStackLayout
                {
                    Spacing = 10,
                    Children =
                    {
                        mark,
                        title,
                        body,
                    },
                },
            };
            var view = new Grid { BackgroundColor = Color.FromArgb("#99071A3D"), Opacity = 0, SafeAreaEdges = SafeAreaEdges.None, FlowDirection = L.Direction, Children = { card } };

            var dialog = new Android.App.Dialog(activity, Android.Resource.Style.ThemeTranslucentNoTitleBar);
            dialog.SetCancelable(false);
            dialog.SetContentView(view.ToPlatform(context), new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
            dialog.Window?.SetLayout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent);
            dialog.Window?.AddFlags(WindowManagerFlags.Secure);

            var still = Motion.Reduced;
            var timer = app.Dispatcher.CreateTimer();
            timer.Interval = TimeSpan.FromMilliseconds(still ? 50 : 16);
            var screen = new Screen(dialog, view, timer);
            var announced = false;
            timer.Tick += (_, _) =>
            {
                var age = screen.Age;
                // Two waits in a row share this screen; the second may have its own words.
                if (Doing is { } doing && doing != title.Text)
                {
                    title.Text = doing;
                }

                view.Opacity = Math.Clamp((age - Appear) / (still ? 1 : 220), 0, 1);
                if (!still)
                {
                    mark.Loop(age / 2400);
                }

                if (!announced && age > Appear)
                {
                    announced = true;
                    SemanticScreenReader.Announce(title.Text);
                }

                if (age > Long)
                {
                    body.Text = L.T("app.busy.long");
                }
            };
            try
            {
                dialog.Show();
            }
            catch (WindowManagerBadTokenException)
            {
                // The activity went away in between; there is nothing to cover.
                return null;
            }

            timer.Start();
            return screen;
        }

        public void Close()
        {
            _timer.Stop();
            try
            {
                _dialog.Dismiss();
            }
            catch (Java.Lang.IllegalArgumentException)
            {
                // The activity was destroyed, and the dialog's window with it.
            }

            _view.DisconnectHandlers();
        }
    }
#endif
}
