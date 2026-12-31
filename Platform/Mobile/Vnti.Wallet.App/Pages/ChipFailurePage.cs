using Vnti.Mrtd;

namespace Vnti.Wallet.App.Pages;

/// <summary>What the traveller chose to do after a chip was not read.</summary>
internal enum ChipNext
{
    Close,
    Again,
    Guide,
    Scan,
    Correct,
}

/// <summary>The three details that open the chip, as entered, and the two ways to correct them.</summary>
/// <param name="Values">Label and value of each.</param>
internal sealed record ChipDetails(Func<IReadOnlyList<(string Label, string Value)>> Values, Func<Task> Scan, bool CanScan, Func<Task> Correct);

/// <summary>
/// Why the chip was not read (ADR-097), one page for each thing the traveller can do about it: no chip was found, the details
/// do not open it, or the contact was lost while reading. When the contact broke before the chip opened the phone cannot tell
/// wrong details from a wrong place, and the page says so.
/// </summary>
internal sealed class ChipFailurePage : ContentPage
{
    private readonly TaskCompletionSource<ChipNext> _next = new();

    private ChipFailurePage(ChipProblem problem, AntennaSpot antenna, ChipDetails? details)
    {
        Title = L.T("app.chip.failed");
        NavigationPage.SetHasNavigationBar(this, false);
        this.Themed(BackgroundColorProperty, "Surface");
        var heading = new Label { Text = L.T("profile.passport.chip"), FontSize = 15, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }.Themed(Label.TextColorProperty, "Muted");
        var close = new Button { Text = "\u2715", FontSize = 20, Style = Ui.Style("LinkButton"), WidthRequest = 48, HorizontalOptions = LayoutOptions.End };
        SemanticProperties.SetDescription(close, L.T("ui.close"));
        close.Clicked += async (_, _) => await EndAsync(ChipNext.Close);
        var top = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], Children = { heading } };
        top.Add(close, 1, 0);
        List<IView> views = [top];
        views.AddRange(problem switch
        {
            ChipProblem.Details or ChipProblem.DetailsOrContact => Details(problem is ChipProblem.Details, details),
            ChipProblem.ContactLost => Lost(antenna),
            _ => NotFound(problem is ChipProblem.NotPassport, antenna),
        });
        Content = Ui.Plain([.. views]);
    }

    /// <summary>Shows the page over the given one; what the traveller chose.</summary>
    public static async Task<ChipNext> ShowAsync(Page over, ChipProblem problem, AntennaSpot antenna, ChipDetails? details)
    {
        var page = new ChipFailurePage(problem, antenna, details);
        await Ui.OpenOverAsync(over.Navigation, page);
        return await page._next.Task;
    }

    protected override bool OnBackButtonPressed()
    {
        _ = EndAsync(ChipNext.Close);
        return true;
    }

    private async Task EndAsync(ChipNext next)
    {
        if (_next.Task.IsCompleted)
        {
            return;
        }

        await Ui.CloseOverAsync(this);
        _next.TrySetResult(next);
    }

    private IEnumerable<IView> NotFound(bool other, AntennaSpot antenna)
    {
        yield return Resting(antenna, null);
        yield return Tag(other ? "app.chip.problem.other" : "app.chip.problem.none", "Warning");
        yield return Ui.Heading(L.T(other ? "app.chip.other.title" : "app.chip.none.title"));
        yield return Words(L.T(other ? "app.chip.other.body" : "app.chip.none.body"));
        yield return Numbered("app.chip.none.1", "app.chip.none.2", "app.chip.none.3");
        yield return Press("app.chip.again", ChipNext.Again);
        yield return Press("app.chip.guide", ChipNext.Guide, "SecondaryButton");
    }

    private IEnumerable<IView> Lost(AntennaSpot antenna)
    {
        yield return Resting(antenna, 0.55);
        yield return Tag("app.chip.problem.opened", "Success");
        yield return Ui.Heading(L.T("app.chip.contact.title"));
        yield return Words(L.T("app.chip.contact.body"));
        yield return Numbered("app.chip.contact.1", "app.chip.contact.2", "app.chip.contact.3");
        yield return Press("app.chip.again", ChipNext.Again);
        yield return Press("app.chip.guide", ChipNext.Guide, "SecondaryButton");
    }

    private IEnumerable<IView> Details(bool refused, ChipDetails? details)
    {
        yield return Tag("app.chip.problem.found", "Success");
        yield return Ui.Heading(L.T(refused ? "app.chip.details.title" : "app.chip.unsure.title"));
        yield return Words(L.T(refused ? "app.chip.details.body" : "app.chip.unsure.body"));
        if (details is null)
        {
            yield return Press("app.chip.again", ChipNext.Again);
            yield return Press("app.chip.guide", ChipNext.Guide, "SecondaryButton");
            yield break;
        }

        yield return Ui.Card([.. details.Values().Select(v => Ui.Fact(v.Label, v.Value))]);
        yield return Ui.Notice(L.T("app.chip.details.mixed"), L.T("app.chip.details.mixedBody"), "Warning");
        if (details.CanScan)
        {
            yield return Press("app.chip.details.scan", ChipNext.Scan);
        }

        yield return Press("app.chip.details.correct", ChipNext.Correct, details.CanScan ? "SecondaryButton" : null);
        yield return Press("app.chip.details.again", ChipNext.Again, "LinkButton");
    }

    private static Grid Resting(AntennaSpot antenna, double? read)
    {
        var picture = new HoldPicture(antenna) { VerticalOptions = LayoutOptions.Center };
        picture.Rest();
        var frame = new Grid { HeightRequest = 300, Children = { picture } };
        AutomationProperties.SetIsInAccessibleTree(frame, false);
        if (read is { } share)
        {
            frame.Children.Add(new ProgressBar { Progress = share, HeightRequest = 10, WidthRequest = 240, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.End }.Themed(ProgressBar.ProgressColorProperty, "Success"));
        }

        return frame;
    }

    private static Border Tag(string text, string tone)
    {
        var tag = Ui.Chip(L.T(text), tone);
        tag.HorizontalOptions = LayoutOptions.Start;
        return tag;
    }

    private static Label Words(string text) => new() { Text = text, FontSize = 16 };

    private static VerticalStackLayout Numbered(params IEnumerable<string> steps) => Ui.Lines(steps.Select((s, i) => (IView)Words($"{i + 1}. {L.T(s)}")));

    private Button Press(string text, ChipNext next, string? style = null)
    {
        var button = new Button { Text = L.T(text) };
        if (style is not null)
        {
            button.Style = Ui.Style(style);
        }

        return Ui.Pressed(button, () => EndAsync(next));
    }
}
