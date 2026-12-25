namespace Vnti.Wallet.App.Pages;

/// <summary>
/// The VNTI mark drawn in code so it can move (ADR-078): the V draws itself and the gold point travels its orbit, behind
/// the V and in front again. The geometry is the 512 unit drawing of Resources/Images/vnti_mark.svg.
/// </summary>
internal sealed class BrandMark : GraphicsView
{
    private readonly Drawing _drawing;

    public BrandMark(double size, bool tile)
    {
        _drawing = new Drawing { Tile = tile };
        Drawable = _drawing;
        WidthRequest = HeightRequest = size;
        HorizontalOptions = LayoutOptions.Center;
        BackgroundColor = Colors.Transparent;
        InputTransparent = true;
        AutomationProperties.SetIsInAccessibleTree(this, false);
    }

    /// <summary>One step of the endless motion used while the app works: 0 to 1 is one turn (2.4 seconds on the web).</summary>
    public void Loop(double turn)
    {
        var p = turn - Math.Floor(turn);
        _drawing.Angle = Math.PI - (p * 2 * Math.PI);
        _drawing.Rest = 0;
        _drawing.Drawn = Easing.CubicInOut.Ease(Math.Clamp(p / 0.45, 0, 1));
        _drawing.Strength = p < 0.8 ? 1 : 1 - ((p - 0.8) / 0.2);
        _drawing.Ghost = 0.22;
        Invalidate();
    }

    /// <summary>One step of the opening: from the still mark of the splash screen, once around the orbit, to the still mark again.</summary>
    public void Open(double progress)
    {
        var p = Math.Clamp(progress, 0, 1);
        var turn = Easing.CubicInOut.Ease(p);
        _drawing.Angle = Drawing.RestAngle - (turn * 2 * Math.PI);
        _drawing.Rest = p < 0.1 ? 1 - (p / 0.1) : p > 0.9 ? (p - 0.9) / 0.1 : 0;
        // The splash screen's complete V fades to a trace, then is drawn again as the point comes round the front.
        _drawing.Drawn = Easing.CubicInOut.Ease(Math.Clamp((p - 0.35) / 0.6, 0, 1));
        _drawing.Strength = 1;
        _drawing.Ghost = p < 0.25 ? 1 - (0.78 * p / 0.25) : 0.22;
        Invalidate();
    }

    public void Still()
    {
        _drawing.Angle = Drawing.RestAngle;
        _drawing.Rest = _drawing.Drawn = _drawing.Strength = 1;
        _drawing.Ghost = 0;
        Invalidate();
    }

    private sealed class Drawing : IDrawable
    {
        public const double RestAngle = -0.41;
        private const float Tilt = -24;
        private static readonly PointF Centre = new(256, 262);
        private static readonly PointF[] V = [new(146, 180), new(246, 356), new(374, 146)];
        private static readonly PointF RestPoint = new(414, 150);
        private static readonly Color Gold = Color.FromArgb("#FBBF24");

        public bool Tile { get; init; }

        public double Angle { get; set; } = RestAngle;

        /// <summary>1 puts the point exactly where the logo has it, just outside the orbit.</summary>
        public double Rest { get; set; } = 1;

        public double Drawn { get; set; } = 1;

        public double Strength { get; set; } = 1;

        public double Ghost { get; set; }

        public void Draw(ICanvas canvas, RectF bounds)
        {
            canvas.SaveState();
            canvas.Antialias = true;
            var scale = Math.Min(bounds.Width, bounds.Height) / 512f;
            canvas.Scale(scale, scale);
            if (Tile)
            {
                var square = new RectF(0, 0, 512, 512);
                canvas.SetFillPaint(new LinearGradientPaint(
                    [new PaintGradientStop(0, Color.FromArgb("#0D2B5E")), new PaintGradientStop(0.55f, Color.FromArgb("#1D4ED8")), new PaintGradientStop(1, Color.FromArgb("#0EA5E9"))],
                    new Point(0, 0), new Point(1, 1)), square);
                canvas.FillRoundedRectangle(square, 116);
            }

            canvas.SaveState();
            canvas.Rotate(Tilt, Centre.X, Centre.Y);
            canvas.StrokeColor = Colors.White.WithAlpha(0.3f);
            canvas.StrokeSize = 14;
            canvas.DrawEllipse(70, 176, 372, 172);
            canvas.RestoreState();

            var inFront = Rest >= 1 || Math.Sin(Angle) > 0;
            if (!inFront)
            {
                Dot(canvas, 24);
            }

            canvas.StrokeSize = 56;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.StrokeLineJoin = LineJoin.Round;
            if (Ghost > 0)
            {
                canvas.StrokeColor = Colors.White.WithAlpha((float)Ghost);
                canvas.DrawPath(Stroke(1));
            }

            if (Drawn > 0 && Strength > 0)
            {
                canvas.StrokeColor = Colors.White.WithAlpha((float)Strength);
                canvas.DrawPath(Stroke(Drawn));
            }

            if (inFront)
            {
                Dot(canvas, 27);
            }

            canvas.RestoreState();
        }

        private void Dot(ICanvas canvas, float radius)
        {
            var (x, y) = (186 * Math.Cos(Angle), 86 * Math.Sin(Angle));
            var tilt = Tilt * Math.PI / 180;
            var px = Centre.X + (x * Math.Cos(tilt)) - (y * Math.Sin(tilt));
            var py = Centre.Y + (x * Math.Sin(tilt)) + (y * Math.Cos(tilt));
            canvas.FillColor = Gold;
            canvas.FillCircle((float)(px + ((RestPoint.X - px) * Rest)), (float)(py + ((RestPoint.Y - py) * Rest)), radius);
        }

        /// <summary>The V from its left end, as far as the pen has come.</summary>
        private static PathF Stroke(double drawn)
        {
            var first = V[0].Distance(V[1]);
            var second = V[1].Distance(V[2]);
            var left = (float)(drawn * (first + second));
            var path = new PathF();
            path.MoveTo(V[0]);
            path.LineTo(Between(V[0], V[1], Math.Min(1, left / first)));
            if (left > first)
            {
                path.LineTo(Between(V[1], V[2], Math.Min(1, (left - first) / second)));
            }

            return path;
        }

        private static PointF Between(PointF a, PointF b, float part) => new(a.X + ((b.X - a.X) * part), a.Y + ((b.Y - a.Y) * part));
    }
}

/// <summary>Whether the traveller turned animations off in the phone's settings; the app then stands still.</summary>
internal static class Motion
{
    public static bool Reduced
    {
        get
        {
#if ANDROID
            return Android.Provider.Settings.Global.GetFloat(Android.App.Application.Context.ContentResolver, Android.Provider.Settings.Global.AnimatorDurationScale, 1f) == 0f;
#else
            return false;
#endif
        }
    }
}
