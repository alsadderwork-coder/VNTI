using Microsoft.Maui.Controls.Shapes;
using Vnti.Mrtd;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// Reading the passport chip, as the holder sees it (Ahmad, 25 and 29 December 2026): a moving picture of where to hold the
/// passport, with the place of this phone's antenna, what the phone is doing, a bar, and what went wrong with a button to
/// try again. Android says only that a chip is there or gone, not how near it is, so a search without a result names the
/// next place to try, and a lost contact asks to move back. Leaving the page ends the read without a word.
/// </summary>
internal sealed class ChipSection : VerticalStackLayout
{
    private static readonly TimeSpan FindWithin = TimeSpan.FromSeconds(40);
    private static readonly TimeSpan ReadWithin = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan HintEvery = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Buzz = TimeSpan.FromMilliseconds(120);

    private readonly LivePage _page;
    private readonly IPassportChipReader _reader;
    private readonly Label _status;
    private readonly HoldPicture _picture;
    private readonly ProgressBar _bar = new() { IsVisible = false, HeightRequest = 8 };
    private readonly VerticalStackLayout _steps = new() { Spacing = 6, IsVisible = false };
    private readonly Button _turnOn;
    private CancellationTokenSource? _running;
    private CancellationTokenSource? _hints;
    private Window? _window;
    private ChipReadOutcome? _unsent;
    private bool _idle = true;

    /// <param name="country">The passport's country as far as known, for a word on where that country puts the chip.</param>
    /// <param name="ready">False when something must be typed or saved first.</param>
    /// <param name="read">Reads once with the given progress and limit.</param>
    /// <param name="accept">Sends what was read. A chip that was read is not read again when only this failed.</param>
    public ChipSection(LivePage page, IPassportChipReader reader, string? country, Func<Task<bool>> ready, Func<IProgress<ChipReadProgress?>, CancellationToken, Task<ChipReadOutcome>> read, Func<ChipReadOutcome, Task> accept)
    {
        _page = page;
        _reader = reader;
        Spacing = 10;
        var antenna = reader.Antenna;
        _picture = new HoldPicture(antenna) { IsVisible = false };
        _status = new Label { FontSize = 16 }.Themed(Label.TextColorProperty, "OnSurface");
        _turnOn = new Button { Text = L.T("app.chip.turnOn"), Style = Ui.Style("SecondaryButton") };
        _turnOn.Clicked += (_, _) => _reader.TurnOn?.Invoke();
        var button = new Button { Text = L.T("app.chip.read") };
        button.Clicked += async (_, _) => await Ui.RunAsync(page, button, async () =>
        {
            if (await ready())
            {
                await ReadAsync(read, accept);
            }
        });
        Children.Add(Ui.SectionTitle(L.T("profile.passport.chip")));
        Children.Add(_status);
        // Where a country puts the chip, when a holder told us.
        Children.Add(Ui.Note(country is not null && L.Texts.Has($"app.chip.where.{country}") ? L.T($"app.chip.where.{country}") : string.Empty));
        Children.Add(Ui.Note(reader.Unavailable is not null && reader.TurnOn is null ? string.Empty : L.T(antenna.Known ? "app.chip.antenna.known" : "app.chip.antenna.unknown",
            ("model", DeviceInfo.Current.Model), ("place", L.T($"app.chip.antenna.{antenna.Part}")))));
        Children.Add(_picture);
        Children.Add(_bar);
        Children.Add(_steps);
        Children.Add(_turnOn);
        Children.Add(button);
        ShowIdle();
        Loaded += (_, _) =>
        {
            // NFC may have been switched on in the phone's settings meanwhile.
            _window = _page.Window;
            _window?.Resumed += Resumed;
            ShowIdle();
        };
        Unloaded += (_, _) =>
        {
            _window?.Resumed -= Resumed;
            _window = null;
            _hints?.Cancel();
            _running?.Cancel();
        };
    }

    /// <summary>The chip could not be read this time.</summary>
    public event EventHandler? Failed;

    private void Resumed(object? sender, EventArgs e) => ShowIdle();

    private void ShowIdle()
    {
        if (_idle)
        {
            _status.Text = _reader.Unavailable ?? L.T("app.chip.lead");
        }

        _turnOn.IsVisible = _reader.TurnOn is not null;
    }

    private async Task ReadAsync(Func<IProgress<ChipReadProgress?>, CancellationToken, Task<ChipReadOutcome>> read, Func<ChipReadOutcome, Task> accept)
    {
        while (_unsent is null)
        {
            string? problem;
            if (_reader.Unavailable is { } reason)
            {
                _idle = true;
                ShowIdle();
                problem = reason;
            }
            else
            {
                (_unsent, problem) = await TryAsync(read);
                if (_unsent is not null)
                {
                    break;
                }

                if (problem is null)
                {
                    return;
                }

                Failed?.Invoke(this, EventArgs.Empty);
            }

            if (!await _page.DisplayAlertAsync(L.T("app.chip.failed"), problem, L.T("app.chip.again"), L.T("ui.close")))
            {
                return;
            }
        }

        Finish(L.T("app.chip.sending"), "Success", done: true);
        try
        {
            await accept(_unsent);
            _unsent = null;
        }
        catch (HomeException e) when (e.IsRefusal)
        {
            // The country does not take this passport: reading it again changes nothing, another passport may.
            _unsent = null;
            var refusal = e.Code switch
            {
                "chip-refused" => L.T("app.chip.refused"),
                "passport-nationality" => L.T("app.chip.otherNationality"),
                _ => Accounts.Sentence(e.Message),
            };
            Finish(refusal, "Danger", done: false);
            await _page.DisplayAlertAsync(L.T("profile.passport.chip"), refusal, L.T("app.ok"));
        }
    }

    /// <summary>One try: what was read, or what the traveller can do about it, or neither when the page was left.</summary>
    private async Task<(ChipReadOutcome? Read, string? Problem)> TryAsync(Func<IProgress<ChipReadProgress?>, CancellationToken, Task<ChipReadOutcome>> read)
    {
        using var limit = new CancellationTokenSource(FindWithin);
        using var left = new CancellationTokenSource();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, left.Token);
        ChipReadPhase? phase = null;
        var over = false;
        _running = left;
        _idle = false;
        Show(null, 0, L.T("app.chip.waiting"));
        _ = HintAsync();
        // Reports arrive on this thread, some only after the read has ended.
        var progress = new Progress<ChipReadProgress?>(p =>
        {
            if (over)
            {
                return;
            }

            if (p is null)
            {
                // Lost: the phone waits for the passport again.
                phase = null;
                limit.CancelAfter(FindWithin);
                Vibrate();
                Show(null, 0, L.T("app.chip.lost"));
                _ = HintAsync();
                return;
            }

            if (phase is null)
            {
                limit.CancelAfter(ReadWithin);
                _hints?.Cancel();
                Vibrate();
            }

            phase = p.Phase;
            Show(phase, p.Share, L.T(phase switch
            {
                ChipReadPhase.Open => "app.chip.opening",
                ChipReadPhase.Read => "app.chip.reading",
                _ => "app.chip.checking",
            }, ("percent", (int)(p.Share * 100))));
        });
        try
        {
            return (await read(progress, stop.Token), null);
        }
        catch (OperationCanceledException) when (left.IsCancellationRequested)
        {
            return (null, null);
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            return (null, Fail(phase is null ? L.T("app.chip.notFound", ("seconds", (int)FindWithin.TotalSeconds)) : L.T("app.chip.slow")));
        }
        catch (ChipException e)
        {
            // The chip opens only with the number and dates printed in the passport.
            return (null, Fail(phase is ChipReadPhase.Open ? $"{L.T("app.chip.retry")}\n\n({e.Message})" : $"{L.T("app.chip.notRead")}\n\n({e.Message})"));
        }
        catch
        {
            Fail(L.T("app.chip.failed"));
            throw;
        }
        finally
        {
            over = true;
            _running = null;
            _hints?.Cancel();
        }
    }

    /// <summary>While no chip is found, names another place every ten seconds and shows it in the picture.</summary>
    private async Task HintAsync()
    {
        _hints?.Cancel();
        using var hints = _hints = new CancellationTokenSource();
        try
        {
            foreach (var hint in new[] { "up", "down", "back" })
            {
                await Task.Delay(HintEvery, hints.Token);
                _picture.Move(hint switch { "up" => -28, "down" => 28, _ => 0 }, back: hint == "back");
                Say(L.T($"app.chip.hint.{hint}"));
            }
        }
        catch (OperationCanceledException)
        {
            // The chip was found, or the try ended.
        }
        finally
        {
            if (_hints == hints)
            {
                _hints = null;
            }
        }
    }

    /// <summary>The phone lies on the passport, so the holder may not see the screen.</summary>
    private static void Vibrate()
    {
        try
        {
            Vibration.Default.Vibrate(Buzz);
        }
        catch (FeatureNotSupportedException)
        {
            // A phone without a vibration motor.
        }
    }

    private void Say(string text)
    {
        if (_status.Text != text)
        {
            _status.Text = text;
            _status.FontAttributes = FontAttributes.Bold;
            _status.Themed(Label.TextColorProperty, "OnSurface");
            SemanticScreenReader.Announce(text);
        }
    }

    private string Fail(string text)
    {
        Finish(L.T("app.chip.failed"), "Danger", done: false);
        return text;
    }

    private void Finish(string text, string tone, bool done)
    {
        _picture.Stop();
        _picture.IsVisible = false;
        _bar.IsVisible = false;
        _steps.IsVisible = done;
        if (done)
        {
            Steps(null, done: true);
        }

        _status.Text = text;
        _status.FontAttributes = FontAttributes.Bold;
        _status.Themed(Label.TextColorProperty, tone);
        SemanticScreenReader.Announce(text);
    }

    private void Show(ChipReadPhase? phase, double share, string text)
    {
        if (phase is null)
        {
            _picture.IsVisible = true;
            _picture.Start();
        }
        else
        {
            _picture.Stop();
            _picture.IsVisible = false;
        }

        _bar.IsVisible = true;
        _bar.Progress = share;
        _bar.Themed(ProgressBar.ProgressColorProperty, "Success");
        _steps.IsVisible = true;
        // The percentage is not read out each time; a screen reader hears the steps.
        _status.Text = text;
        _status.FontAttributes = FontAttributes.Bold;
        _status.Themed(Label.TextColorProperty, "OnSurface");
        Steps(phase, done: false);
    }

    /// <summary>Find, open, read, check: a tick for what is done, an arrow for what runs. Drawn again only when a step changed.</summary>
    private void Steps(ChipReadPhase? phase, bool done)
    {
        var current = done ? 4 : phase is { } p ? (int)p + 1 : 0;
        if (_steps.BindingContext is int shown && shown == current)
        {
            return;
        }

        _steps.BindingContext = current;
        _steps.Children.Clear();
        string[] names = ["find", "open", "read", "check"];
        for (var i = 0; i < names.Length; i++)
        {
            var mark = i < current ? "✓" : i == current ? "➤" : "○";
            var line = new Label { Text = $"{mark}  {L.T($"app.chip.step.{names[i]}")}", FontSize = 15, FontAttributes = i == current ? FontAttributes.Bold : FontAttributes.None }
                .Themed(Label.TextColorProperty, i < current ? "Success" : i == current ? "OnSurface" : "Muted");
            _steps.Children.Add(line);
            if (i == current)
            {
                SemanticScreenReader.Announce(L.T($"app.chip.step.{names[i]}"));
            }
        }
    }

    /// <summary>
    /// A closed passport, and a phone that comes to lie on it over and over, so that its antenna, the gold circle, is over
    /// the middle of the cover.
    /// </summary>
    private sealed class HoldPicture : Grid
    {
        private const double Away = 130;
        private const double PhoneWidth = 84;
        private const double PhoneHeight = 172;
        private readonly Border _phone;
        private readonly Border _passport;
        private readonly View _cover;
        private readonly Ellipse _wave;
        private readonly double _x;
        private readonly double _y;
        private double _shift;
        private CancellationTokenSource? _moving;

        public HoldPicture(AntennaSpot antenna)
        {
            HeightRequest = 300;
            FlowDirection = FlowDirection.LeftToRight;
            AutomationProperties.SetIsInAccessibleTree(this, false);
            // From the middle of the phone to its antenna.
            _x = (antenna.X - 0.5) * PhoneWidth;
            _y = (antenna.Y - 0.5) * PhoneHeight;
            var gold = Ui.Color("BrandGold", Colors.Gold);
            var chip = new Border { WidthRequest = 30, HeightRequest = 20, StrokeThickness = 2, Stroke = gold, StrokeShape = new RoundRectangle { CornerRadius = 4 }, Content = new Ellipse { WidthRequest = 8, HeightRequest = 8, Stroke = gold, StrokeThickness = 2, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center } };
            _cover = new VerticalStackLayout
            {
                Spacing = 16,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label { Text = "PASSPORT", FontSize = 13, CharacterSpacing = 2, FontAttributes = FontAttributes.Bold, TextColor = gold, HorizontalTextAlignment = TextAlignment.Center },
                    new Ellipse { WidthRequest = 46, HeightRequest = 46, Stroke = gold, StrokeThickness = 2, HorizontalOptions = LayoutOptions.Center },
                    chip,
                },
            };
            _passport = new Border
            {
                WidthRequest = 126,
                HeightRequest = 176,
                StrokeThickness = 0,
                BackgroundColor = Ui.Color("BrandNavy", Colors.Navy),
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(4, 12, 4, 12) },
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Content = _cover,
            };
            _wave = new Ellipse { WidthRequest = 60, HeightRequest = 60, StrokeThickness = 4, Stroke = gold, Opacity = 0, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
            _phone = new Border
            {
                WidthRequest = PhoneWidth,
                HeightRequest = PhoneHeight,
                StrokeThickness = 4,
                Stroke = Color.FromArgb("#1F2937"),
                BackgroundColor = Color.FromArgb("#E64B5563"),
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Content = new Ellipse { WidthRequest = 22, HeightRequest = 22, Fill = gold, TranslationX = _x, TranslationY = _y, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center },
            };
            Children.Add(_passport);
            Children.Add(_phone);
            Children.Add(_wave);
        }

        /// <summary>The next place to try: higher or lower on the cover, or on the back cover.</summary>
        public void Move(double shift, bool back)
        {
            _shift = shift;
            _cover.IsVisible = !back;
        }

        public async void Start()
        {
            if (_moving is not null)
            {
                return;
            }

            Move(0, back: false);
            using var moving = _moving = new CancellationTokenSource();
            try
            {
                while (!moving.IsCancellationRequested)
                {
                    var shift = _shift;
                    _wave.Opacity = 0;
                    _wave.TranslationY = shift;
                    _phone.TranslationX = Away;
                    _phone.TranslationY = shift - _y;
                    _phone.Opacity = 1;
                    await _phone.TranslateToAsync(-_x, shift - _y, 900, Easing.CubicInOut);
                    _wave.Scale = 0.6;
                    _wave.Opacity = 1;
                    await Task.WhenAll(_wave.ScaleToAsync(2, 900, Easing.CubicOut), _wave.FadeToAsync(0, 900));
                    // Also with the phone's animations switched off, where each move ends at once.
                    await Task.Delay(1400, moving.Token);
                }
            }
            catch (OperationCanceledException)
            {
                // The chip was found, or the page was left.
            }
        }

        public void Stop()
        {
            var moving = _moving;
            _moving = null;
            moving?.Cancel();
        }
    }
}
