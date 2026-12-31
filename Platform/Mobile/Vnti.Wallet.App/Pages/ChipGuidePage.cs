using Microsoft.Maui.Controls.Shapes;

namespace Vnti.Wallet.App.Pages;

/// <summary>
/// "Show me how" (ADR-096): reading the passport chip in four pictures, with the place of this phone's antenna and a word on
/// where the traveller's country puts the chip. It opens by itself the first time.
/// </summary>
internal sealed class ChipGuidePage : ContentPage
{
    private const int Steps = 4;
    private readonly TaskCompletionSource<bool> _done = new();
    private readonly AntennaSpot _antenna;
    private readonly string? _country;
    private readonly Label _count = new Label { FontSize = 15, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }.Themed(Label.TextColorProperty, "Muted");
    private readonly ContentView _picture = new() { HeightRequest = 330 };
    private readonly Label _title = Ui.Heading(string.Empty);
    private readonly VerticalStackLayout _words = new() { Spacing = 8 };
    private readonly HorizontalStackLayout _dots = new() { Spacing = 8, HorizontalOptions = LayoutOptions.Center };
    private readonly Button _next = new();
    private readonly Button _back = new() { Text = L.T("ui.back"), Style = Ui.Style("LinkButton"), HorizontalOptions = LayoutOptions.Center };
    private HoldPicture? _hold;
    private int _step;

    private ChipGuidePage(AntennaSpot antenna, string? country)
    {
        _antenna = antenna;
        _country = country;
        Title = L.T("app.chip.guide");
        NavigationPage.SetHasNavigationBar(this, false);
        this.Themed(BackgroundColorProperty, "Surface");
        var close = new Button { Text = "\u2715", FontSize = 20, Style = Ui.Style("LinkButton"), WidthRequest = 48, HorizontalOptions = LayoutOptions.End };
        SemanticProperties.SetDescription(close, L.T("ui.close"));
        close.Clicked += async (_, _) => await EndAsync(read: false);
        var top = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], Children = { _count } };
        top.Add(close, 1, 0);
        _next.Clicked += async (_, _) =>
        {
            if (_step == Steps - 1)
            {
                await EndAsync(read: true);
                return;
            }

            _step++;
            Show();
        };
        _back.Clicked += (_, _) =>
        {
            _step--;
            Show();
        };
        AutomationProperties.SetIsInAccessibleTree(_dots, false);
        Content = Ui.Plain(top, _picture, _title, _words, _dots, _next, _back);
        Show();
    }

    /// <summary>Shows the pictures; true when the traveller goes on to read the chip.</summary>
    public static async Task<bool> ShowAsync(Page over, AntennaSpot antenna, string? country)
    {
        Preferences.Default.Set("chip_guide_seen", true);
        var guide = new ChipGuidePage(antenna, country);
        await Ui.OpenOverAsync(over.Navigation, guide);
        return await guide._done.Task;
    }

    protected override bool OnBackButtonPressed()
    {
        _ = _step == 0 ? EndAsync(read: false) : BackAsync();
        return true;

        Task BackAsync()
        {
            _step--;
            Show();
            return Task.CompletedTask;
        }
    }

    private async Task EndAsync(bool read)
    {
        _hold?.Stop();
        await Ui.CloseOverAsync(this);
        _done.TrySetResult(read);
    }

    private static Grid Way(string[] lines, string way)
    {
        var icon = new Grid { WidthRequest = 28, HeightRequest = 28, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        foreach (var line in lines)
        {
            icon.Children.Add(Icon.Line(line, "Primary"));
        }

        var frame = new Border { WidthRequest = 48, HeightRequest = 48, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 14 }, VerticalOptions = LayoutOptions.Start, Content = icon }.Themed(BackgroundColorProperty, "SuccessSubtle");
        AutomationProperties.SetIsInAccessibleTree(frame, false);
        var row = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)], ColumnSpacing = 14, Margin = new Thickness(0, 6, 0, 0), Children = { frame } };
        row.Add(Ui.Lines([new Label { Text = L.T($"app.chip.guide.{way}.title"), FontSize = 17, FontAttributes = FontAttributes.Bold }, Ui.Note(L.T($"app.chip.guide.{way}.body"))]), 1, 0);
        return row;
    }

    private void Show()
    {
        _hold?.Stop();
        _hold = null;
        _count.Text = L.T("app.chip.guide.step", ("step", _step + 1), ("of", Steps));
        _title.Text = L.T($"app.chip.guide.{_step + 1}.title");
        _words.Children.Clear();
        _words.Children.Add(new Label { Text = L.T($"app.chip.guide.{_step + 1}.body"), FontSize = 16 });
        switch (_step)
        {
            case 0:
                _picture.Content = PassportArt.PhotoPage(1.7, marked: true);
                // Both ways, in the words of the buttons on the page behind (ADR-097).
                _words.Children.Add(Way(["M4,8 L4,6 A2,2 0 0 1 6,4 L8,4", "M16,4 L18,4 A2,2 0 0 1 20,6 L20,8", "M20,16 L20,18 A2,2 0 0 1 18,20 L16,20", "M8,20 L6,20 A2,2 0 0 1 4,18 L4,16", "M7,10.5 L17,10.5", "M7,14 L17,14"], "scan"));
                _words.Children.Add(Way(["M4.5,6 L19.5,6 A2,2 0 0 1 21.5,8 L21.5,16 A2,2 0 0 1 19.5,18 L4.5,18 A2,2 0 0 1 2.5,16 L2.5,8 A2,2 0 0 1 4.5,6 Z", "M6,10 L6.2,10", "M10,10 L10.2,10", "M14,10 L14.2,10", "M18,10 L18.2,10", "M8,14 L16,14"], "type"));
                break;
            case 1:
                var closed = PassportArt.Cover(PassportArt.Print(symbol: true, 1.5), 1.5);
                var tag = Ui.Chip(L.T("app.chip.guide.closed"), "Success");
                tag.HorizontalOptions = LayoutOptions.End;
                tag.VerticalOptions = LayoutOptions.Start;
                _picture.Content = new Grid { Children = { closed, tag } };
                break;
            default:
                _hold = new HoldPicture(_antenna) { VerticalOptions = LayoutOptions.Center };
                _picture.Content = _hold;
                if (_step == 2)
                {
                    _hold.Start();
                    _words.Children.Add(Ui.Note(L.T(_antenna.Known ? "app.chip.antenna.known" : "app.chip.antenna.unknown", ("model", DeviceInfo.Current.Model), ("place", L.T($"app.chip.antenna.{_antenna.Part}")))));
                    if (_country is not null && L.Texts.Has($"app.chip.where.{_country}"))
                    {
                        // Where a country puts the chip, when a holder told us.
                        _words.Children.Add(Ui.Note(L.T($"app.chip.where.{_country}")));
                    }
                }
                else
                {
                    _hold.Rest();
                    var bar = new ProgressBar { Progress = 0.65, HeightRequest = 10, WidthRequest = 240, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.End }.Themed(ProgressBar.ProgressColorProperty, "Success");
                    AutomationProperties.SetIsInAccessibleTree(bar, false);
                    _picture.Content = new Grid { Children = { _hold, bar } };
                }

                break;
        }

        _dots.Children.Clear();
        for (var i = 0; i < Steps; i++)
        {
            _dots.Children.Add(new Border { WidthRequest = i == _step ? 24 : 9, HeightRequest = 9, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 5 } }.Themed(BackgroundColorProperty, i == _step ? "Primary" : "Outline"));
        }

        _next.Text = L.T(_step == Steps - 1 ? "app.chip.read" : "app.chip.guide.next");
        _back.IsVisible = _step > 0;
        SemanticScreenReader.Announce($"{_count.Text}. {_title.Text}");
    }
}
