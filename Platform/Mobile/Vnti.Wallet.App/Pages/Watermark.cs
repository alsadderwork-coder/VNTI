namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The moving "VNTI" across the card page. It is drawn instead of being a label that moves: each move of a label is
/// reported to the phone's accessibility services, twenty times a second, and a reader then never finds the screen at rest.
/// </summary>
internal sealed class Watermark : GraphicsView
{
    private readonly Drawing _drawing = new();

    public Watermark()
    {
        Drawable = _drawing;
        BackgroundColor = Colors.Transparent;
        InputTransparent = true;
        AutomationProperties.SetIsInAccessibleTree(this, false);
    }

    /// <summary>The watermark turns and drifts with the clock, so a still image never matches the live screen.</summary>
    public void Move(DateTimeOffset now)
    {
        _drawing.Seconds = now.ToUnixTimeMilliseconds() / 1000.0;
        Invalidate();
    }

    private sealed class Drawing : IDrawable
    {
        private const float Width = 300;
        private const float Height = 100;

        public double Seconds { get; set; }

        public void Draw(ICanvas canvas, RectF bounds)
        {
            canvas.SaveState();
            canvas.Translate(
                bounds.Center.X + (float)(Math.Sin(Seconds / 2) * 60),
                bounds.Center.Y + (float)(Math.Cos(Seconds / 3) * 120));
            canvas.Rotate((float)(Seconds * 12 % 360));
            canvas.Font = Microsoft.Maui.Graphics.Font.DefaultBold;
            canvas.FontSize = 64;
            canvas.FontColor = Color.FromArgb(Ui.IsDark ? "#E6E9F2" : "#030519").WithAlpha(0.08f);
            canvas.DrawString("VNTI", -Width / 2, -Height / 2, Width, Height, HorizontalAlignment.Center, VerticalAlignment.Center);
            canvas.RestoreState();
        }
    }
}
