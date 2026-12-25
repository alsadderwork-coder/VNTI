using Microsoft.Maui.Controls.Shapes;
using Vnti.Mrtd;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// Reading the passport chip, as the holder sees it (Ahmad, 25 December 2026): a moving picture of where to hold the
/// passport, what the phone is doing, a bar, and what went wrong with a button to try again. A search for the chip ends
/// after half a minute, a read that hangs after one; leaving the page ends it without a word.
/// </summary>
internal sealed class ChipSection : VerticalStackLayout
{
    private static readonly TimeSpan FindWithin = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ReadWithin = TimeSpan.FromSeconds(60);

    private readonly LivePage _page;
    private readonly IPassportChipReader _reader;
    private readonly Label _status;
    private readonly HoldPicture _picture = new() { IsVisible = false };
    private readonly ProgressBar _bar = new() { IsVisible = false, HeightRequest = 8 };
    private readonly VerticalStackLayout _steps = new() { Spacing = 6, IsVisible = false };
    private readonly Button _turnOn;
    private CancellationTokenSource? _running;
    private Window? _window;
    private bool _idle = true;

    /// <param name="read">Reads once with the given progress and limit, and keeps what was read.</param>
    /// <param name="ready">False when something must be saved first.</param>
    public ChipSection(LivePage page, IPassportChipReader reader, string issuingCountry, Func<Task<bool>> ready, Func<IProgress<ChipReadProgress>, CancellationToken, Task> read)
    {
        _page = page;
        _reader = reader;
        Spacing = 10;
        _status = new Label { FontSize = 16 }.Themed(Label.TextColorProperty, "OnSurface");
        _turnOn = new Button { Text = L.T("app.chip.turnOn"), Style = Ui.Style("SecondaryButton") };
        _turnOn.Clicked += (_, _) => _reader.TurnOn?.Invoke();
        var button = new Button { Text = L.T("app.chip.read") };
        button.Clicked += async (_, _) => await Ui.RunAsync(page, button, async () =>
        {
            if (await ready())
            {
                await ReadAsync(read);
            }
        });
        Children.Add(Ui.SectionTitle(L.T("profile.passport.chip")));
        Children.Add(_status);
        // Where a country puts the chip, when a holder told us.
        Children.Add(Ui.Note(L.Texts.Has($"app.chip.where.{issuingCountry}") ? L.T($"app.chip.where.{issuingCountry}") : string.Empty));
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
            _running?.Cancel();
        };
    }

    private void Resumed(object? sender, EventArgs e) => ShowIdle();

    private void ShowIdle()
    {
        if (_idle)
        {
            _status.Text = _reader.Unavailable ?? L.T("app.chip.lead");
        }

        _turnOn.IsVisible = _reader.TurnOn is not null;
    }

    private async Task ReadAsync(Func<IProgress<ChipReadProgress>, CancellationToken, Task> read)
    {
        while (true)
        {
            string problem;
            if (_reader.Unavailable is { } reason)
            {
                _idle = true;
                ShowIdle();
                problem = reason;
            }
            else
            {
                switch (await TryAsync(read))
                {
                    case null:
                        return;
                    case { } failure:
                        problem = failure;
                        break;
                }
            }

            if (!await _page.DisplayAlertAsync(L.T("app.chip.failed"), problem, L.T("app.chip.again"), L.T("ui.close")))
            {
                return;
            }
        }
    }

    /// <summary>One try. Null when the chip was read or the page was left; else what the traveller can do about it.</summary>
    private async Task<string?> TryAsync(Func<IProgress<ChipReadProgress>, CancellationToken, Task> read)
    {
        using var limit = new CancellationTokenSource(FindWithin);
        using var left = new CancellationTokenSource();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, left.Token);
        ChipReadPhase? phase = null;
        var over = false;
        _running = left;
        _idle = false;
        Show(null, 0, L.T("app.chip.waiting"));
        // Reports arrive on this thread, some only after the read has ended.
        var progress = new Progress<ChipReadProgress>(p =>
        {
            if (over)
            {
                return;
            }

            if (phase is null)
            {
                limit.CancelAfter(ReadWithin);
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
            await read(progress, stop.Token);
            over = true;
            Finish(L.T("app.chip.done"), "Success", done: true);
            return null;
        }
        catch (OperationCanceledException) when (left.IsCancellationRequested)
        {
            return null;
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            return Fail(L.T(phase is null ? "app.chip.notFound" : "app.chip.slow"));
        }
        catch (ChipException e)
        {
            // The chip opens only with the number and dates printed in the passport.
            return Fail(phase is ChipReadPhase.Open ? $"{L.T("app.chip.retry")}\n\n({e.Message})" : $"{L.T("app.chip.notRead")}\n\n({e.Message})");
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
        if (_status.Text != text)
        {
            _status.Text = text;
            _status.FontAttributes = FontAttributes.Bold;
            _status.Themed(Label.TextColorProperty, "OnSurface");
        }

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

    /// <summary>A closed passport, and a phone that comes to lie on its front cover, over and over.</summary>
    private sealed class HoldPicture : Grid
    {
        private const double Away = 130;
        private readonly Border _phone;
        private readonly Ellipse _wave;
        private CancellationTokenSource? _moving;

        public HoldPicture()
        {
            HeightRequest = 210;
            FlowDirection = FlowDirection.LeftToRight;
            AutomationProperties.SetIsInAccessibleTree(this, false);
            var gold = Ui.Color("BrandGold", Colors.Gold);
            var chip = new Border { WidthRequest = 30, HeightRequest = 20, StrokeThickness = 2, Stroke = gold, StrokeShape = new RoundRectangle { CornerRadius = 4 }, Content = new Ellipse { WidthRequest = 8, HeightRequest = 8, Stroke = gold, StrokeThickness = 2, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center } };
            var passport = new Border
            {
                WidthRequest = 126,
                HeightRequest = 176,
                StrokeThickness = 0,
                BackgroundColor = Ui.Color("BrandNavy", Colors.Navy),
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(4, 12, 4, 12) },
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Content = new VerticalStackLayout
                {
                    Spacing = 16,
                    VerticalOptions = LayoutOptions.Center,
                    Children =
                    {
                        new Label { Text = "PASSPORT", FontSize = 13, CharacterSpacing = 2, FontAttributes = FontAttributes.Bold, TextColor = gold, HorizontalTextAlignment = TextAlignment.Center },
                        new Ellipse { WidthRequest = 46, HeightRequest = 46, Stroke = gold, StrokeThickness = 2, HorizontalOptions = LayoutOptions.Center },
                        chip,
                    },
                },
            };
            _wave = new Ellipse { WidthRequest = 60, HeightRequest = 60, StrokeThickness = 4, Stroke = gold, Opacity = 0, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
            _phone = new Border
            {
                WidthRequest = 92,
                HeightRequest = 186,
                StrokeThickness = 4,
                Stroke = Color.FromArgb("#1F2937"),
                BackgroundColor = Color.FromArgb("#E64B5563"),
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Content = new Label { Text = "VNTI", FontSize = 13, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center },
            };
            Children.Add(passport);
            Children.Add(_phone);
            Children.Add(_wave);
        }

        public async void Start()
        {
            if (_moving is not null)
            {
                return;
            }

            using var moving = _moving = new CancellationTokenSource();
            try
            {
                while (!moving.IsCancellationRequested)
                {
                    _wave.Opacity = 0;
                    _phone.TranslationX = Away;
                    _phone.Opacity = 1;
                    await _phone.TranslateToAsync(0, 0, 900, Easing.CubicInOut);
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
