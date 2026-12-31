using Microsoft.Maui.Controls.Shapes;

namespace Vnti.Wallet.App.Pages;

/// <summary>Where the phone is laid on the passport.</summary>
internal enum HoldPlace
{
    Front,
    Back,
    PhotoPage,
}

/// <summary>
/// A closed passport, and a phone that comes to lie on it over and over, so that its antenna, the gold circle, is over
/// the middle of the cover.
/// </summary>
internal sealed class HoldPicture : Grid
{
    private const double Away = 130;
    private const double PhoneWidth = 84;
    private const double PhoneHeight = 172;
    private readonly Border _phone;
    private readonly Border _passport;
    private readonly View _cover;
    private readonly View _photoPage;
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
        _cover = PassportArt.Print(symbol: true);
        _passport = PassportArt.Cover(_cover);
        _photoPage = PassportArt.PhotoPage();
        _photoPage.IsVisible = false;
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
        Children.Add(_photoPage);
        Children.Add(_phone);
        Children.Add(_wave);
    }

    /// <summary>The next place to try: higher or lower on the cover, on the back cover, or on the open photo page.</summary>
    public void Move(double shift, HoldPlace place)
    {
        _shift = shift;
        _cover.IsVisible = place == HoldPlace.Front;
        _passport.IsVisible = place != HoldPlace.PhotoPage;
        _photoPage.IsVisible = place == HoldPlace.PhotoPage;
        if (_moving is null || Motion.Reduced)
        {
            Rest();
        }
    }

    /// <summary>The phone lies where it should, without moving.</summary>
    public void Rest()
    {
        _wave.Opacity = 0;
        _phone.Opacity = 1;
        _phone.TranslationX = -_x;
        _phone.TranslationY = _shift - _y;
    }

    public async void Start()
    {
        if (_moving is not null)
        {
            return;
        }

        _shift = 0;
        Move(0, HoldPlace.Front);
        if (Motion.Reduced)
        {
            return;
        }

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
