using System.Diagnostics;

namespace Vnti.Wallet.App.Pages;

/// <summary>The mark and name at the top of the opening and of the first screen. Both place it the same way, so one becomes the other.</summary>
internal sealed class BrandHeader : VerticalStackLayout
{
    public const double Top = 64;
    public const double MarkSize = 96;

    public BrandHeader()
    {
        Spacing = 6;
        Margin = new Thickness(24, Top, 24, 0);
        VerticalOptions = LayoutOptions.Start;
        Mark = new BrandMark(MarkSize, tile: false);
        Name = new Label { Text = "VNTI", FontSize = 34, FontAttributes = FontAttributes.Bold, CharacterSpacing = 6, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center };
        Children.Add(Mark);
        Children.Add(Name);
    }

    public BrandMark Mark { get; }

    public Label Name { get; }
}

/// <summary>
/// The opening (ADR-078), shown while the saved session is restored. It starts as the system splash screen ends (the still
/// mark on navy), sends the gold point round while the V is drawn, brings in the name, and moves both to where the first
/// screen has them. Its length is fixed at about 1.5 seconds; a session that takes longer keeps the point travelling.
/// </summary>
internal sealed class OpeningPage : ContentPage
{
    private const double Turn = 1000;
    private const double NameAt = 750;
    private const double Rise = 1180;
    private const double End = 1500;
    private readonly BrandHeader _header = new();
    private readonly BoxView _navy = new() { Color = Color.FromArgb("#0D2B5E") };
    private readonly TaskCompletionSource _shown = new();

    public OpeningPage()
    {
        Background = Ui.BrandGradient;
        _header.Name.Opacity = 0;
        _header.Opacity = 0;
        var root = new Grid { SafeAreaEdges = SafeAreaEdges.None };
        root.Add(_navy);
        root.Add(new Grid { Children = { _header } });
        Content = root;
        NavigationPage.SetHasNavigationBar(this, false);
        _header.SizeChanged += (_, _) =>
        {
            if (_header.Height > 0)
            {
                _shown.TrySetResult();
            }
        };
        SemanticProperties.SetDescription(_header, L.T("app.starting"));
    }

    /// <summary>Plays the opening and returns when both it and <paramref name="work"/> have ended.</summary>
    public async Task PlayAsync(Task work)
    {
        await Task.WhenAny(_shown.Task, Task.Delay(1000));
        var centre = Math.Max(0, (Height / 2) - BrandHeader.Top - (BrandHeader.MarkSize / 2));
        _header.AnchorY = _header.Height > 0 ? BrandHeader.MarkSize / 2 / _header.Height : 0.5;
        if (Motion.Reduced)
        {
            _header.Mark.Still();
            _header.TranslationY = centre;
            _header.Name.Opacity = _header.Opacity = 1;
            _navy.Opacity = 0;
            await Task.WhenAll(Finished(work), Task.Delay(600));
            _header.TranslationY = 0;
            return;
        }

        Place(centre, 0);
        _header.Mark.Open(0);
        _header.Opacity = 1;

        var clock = Stopwatch.StartNew();
        var ended = new TaskCompletionSource();
        double? resumed = null;
        var timer = Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(16);
        timer.Tick += (_, _) =>
        {
            var t = clock.Elapsed.TotalMilliseconds;
            _navy.Opacity = 1 - Math.Clamp(t / 700, 0, 1);
            _header.Name.Opacity = Math.Clamp((t - NameAt) / 300, 0, 1);
            if (t < Rise)
            {
                _header.Mark.Open(t / Turn);
                return;
            }

            if (!work.IsCompleted && resumed is null)
            {
                _header.Mark.Open((t - Rise) % 2400 / 2400);
                return;
            }

            if (resumed is null)
            {
                resumed = t;
                _header.Mark.Still();
            }

            var moved = Math.Clamp((t - resumed.Value) / (End - Rise), 0, 1);
            Place(centre, Easing.CubicInOut.Ease(moved));

            if (moved >= 1)
            {
                timer.Stop();
                ended.TrySetResult();
            }
        };
        timer.Start();
        await ended.Task;
    }

    private void Place(double centre, double moved)
    {
        _header.TranslationY = centre * (1 - moved);
        _header.Scale = 1.5 - (0.5 * moved);
    }

    private static async Task Finished(Task work)
    {
        try
        {
            await work;
        }
        catch (Exception)
        {
            // The caller reads the outcome from the task itself.
        }
    }
}
