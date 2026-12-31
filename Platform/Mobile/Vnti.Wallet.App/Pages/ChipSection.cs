using Microsoft.Maui.Controls.Shapes;
using Vnti.Mrtd;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// Reading the passport chip, as the holder sees it (Ahmad, 25 and 29 December 2026): a moving picture of where to hold the
/// passport, with the place of this phone's antenna, what the phone is doing, a bar, and what went wrong with a button to
/// try again. What went wrong is said by <see cref="ChipFailurePage"/>: no chip, wrong details, and a lost contact are three
/// different things (ADR-097). Android says only that a chip is there or gone, not how near it is, so a search without a result names the
/// next place to try, and a lost contact asks to move back. "Show me how" explains it in four pictures (ADR-096). Leaving the page ends the read without a word.
/// </summary>
internal sealed class ChipSection : VerticalStackLayout
{
    private static readonly TimeSpan FindWithin = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ReadWithin = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan HintEvery = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Buzz = TimeSpan.FromMilliseconds(120);

    private readonly LivePage _page;
    private readonly IPassportChipReader _reader;
    private readonly string? _country;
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

    private const string GuideSeen = "chip_guide_seen";

    /// <summary>Refused details are mostly a typing mistake, so they count as a failed read only the third time.</summary>
    private const int RefusalsThatFail = 3;
    private readonly ChipDetails? _details;
    private int _refusals;

    /// <param name="country">The passport's country as far as known, for a word on where that country puts the chip.</param>
    /// <param name="ready">False when something must be typed or saved first.</param>
    /// <param name="read">Reads once with the given progress and limit.</param>
    /// <param name="accept">Sends what was read. A chip that was read is not read again when only this failed.</param>
    /// <param name="details">The three details that open the chip and how to correct them; null when they are known to be right.</param>
    public ChipSection(LivePage page, IPassportChipReader reader, string? country, Func<Task<bool>> ready, Func<IProgress<ChipReadProgress?>, CancellationToken, Task<ChipReadOutcome>> read, Func<ChipReadOutcome, Task> accept, ChipDetails? details = null)
    {
        _details = details;
        _page = page;
        _reader = reader;
        _country = country;
        Spacing = 10;
        var antenna = reader.Antenna;
        _picture = new HoldPicture(antenna) { IsVisible = false };
        _status = new Label { FontSize = 16 }.Themed(Label.TextColorProperty, "OnSurface");
        _turnOn = new Button { Text = L.T("app.chip.turnOn"), Style = Ui.Style("SecondaryButton") };
        _turnOn.Clicked += (_, _) => _reader.TurnOn?.Invoke();
        var button = new Button { Text = L.T("app.chip.read") };
        Task PressedAsync(bool guided) => Ui.RunAsync(page, button, async () =>
        {
            // The first time the pictures come first; their last one has the same button.
            if (!guided && !Preferences.Default.Get(GuideSeen, false) && reader.Unavailable is null && !await GuideAsync())
            {
                return;
            }

            if (await ready())
            {
                await ReadAsync(read, accept);
            }
        });
        button.Clicked += async (_, _) => await PressedAsync(guided: false);
        var how = Ui.Pressed(new Button { Text = L.T("app.chip.guide"), Style = Ui.Style("SecondaryButton") }, async () =>
        {
            if (await GuideAsync())
            {
                await PressedAsync(guided: true);
            }
        });
        how.IsVisible = reader.Unavailable is null || reader.TurnOn is not null;
        Children.Add(Ui.SectionTitle(L.T("profile.passport.chip")));
        Children.Add(_status);
        Children.Add(_picture);
        Children.Add(_bar);
        Children.Add(_steps);
        Children.Add(_turnOn);
        Children.Add(how);
        Children.Add(button);
        ShowIdle();
        Task<bool> GuideAsync() => ChipGuidePage.ShowAsync(page, antenna, country);
        Loaded += (_, _) =>
        {
            if (!Preferences.Default.Get(GuideSeen, false) && reader.Unavailable is null && IsShown())
            {
                Dispatcher.Dispatch(async () =>
                {
                    if (!Ui.IsCovered && await GuideAsync())
                    {
                        await PressedAsync(guided: true);
                    }
                });
            }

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

    /// <summary>The chip could not be read this time, so another way may be offered.</summary>
    public event EventHandler? Failed;

    /// <summary>Not inside a part of the page that is folded away.</summary>
    private bool IsShown()
    {
        for (Element? part = this; part is VisualElement view; part = part.Parent)
        {
            if (!view.IsVisible)
            {
                return false;
            }
        }

        return true;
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

    private async Task ReadAsync(Func<IProgress<ChipReadProgress?>, CancellationToken, Task<ChipReadOutcome>> read, Func<ChipReadOutcome, Task> accept)
    {
        while (_unsent is null)
        {
            if (_reader.Unavailable is { } reason)
            {
                _idle = true;
                ShowIdle();
                Failed?.Invoke(this, EventArgs.Empty);
                await _page.DisplayAlertAsync(L.T("app.chip.failed"), reason, L.T("app.ok"));
                return;
            }

            (_unsent, var problem) = await TryAsync(read);
            if (_unsent is not null)
            {
                break;
            }

            if (problem is not { } why)
            {
                return;
            }

            if (why is not (ChipProblem.Details or ChipProblem.DetailsOrContact) || ++_refusals >= RefusalsThatFail)
            {
                Failed?.Invoke(this, EventArgs.Empty);
            }

            switch (await ChipFailurePage.ShowAsync(_page, why, _reader.Antenna, _details))
            {
                case ChipNext.Again:
                    continue;
                case ChipNext.Guide when await ChipGuidePage.ShowAsync(_page, _reader.Antenna, _country):
                    continue;
                case ChipNext.Scan:
                    await _details!.Scan();
                    return;
                case ChipNext.Correct:
                    await _details!.Correct();
                    return;
                default:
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

    /// <summary>One try: what was read, or why not, or neither when the page was left.</summary>
    private async Task<(ChipReadOutcome? Read, ChipProblem? Problem)> TryAsync(Func<IProgress<ChipReadProgress?>, CancellationToken, Task<ChipReadOutcome>> read)
    {
        using var limit = new CancellationTokenSource(FindWithin);
        using var left = new CancellationTokenSource();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, left.Token);
        ChipReadPhase? phase = null;
        var attempt = new ChipAttempt();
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
            attempt.Reached(p.Phase);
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
            return (null, Fail(attempt.Problem(), "the time was over"));
        }
        catch (ChipException e)
        {
            return (null, Fail(attempt.Problem(e), e.Message));
        }
        catch
        {
            Finish(L.T("app.chip.failed"), "Danger", done: false);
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
            foreach (var hint in new[] { "up", "down", "back", "photo" })
            {
                await Task.Delay(HintEvery, hints.Token);
                _picture.Move(hint switch { "up" => -28, "down" => 28, _ => 0 }, hint switch { "back" => HoldPlace.Back, "photo" => HoldPlace.PhotoPage, _ => HoldPlace.Front });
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

    /// <param name="technical">For the phone's log only: the traveller reads what to do, not what the chip answered.</param>
    private ChipProblem Fail(ChipProblem problem, string technical)
    {
        Console.WriteLine($"VNTI chip: {problem}: {technical}");
        Finish(L.T("app.chip.failed"), "Danger", done: false);
        return problem;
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
}
