namespace Vnti.Wallet.Core.Traveller;

/// <summary>
/// Where a phone reads a chip (ADR-083): the place of its NFC antenna as a share of the width and height, seen from the
/// screen, the phone upright. Android 14 and later report it for many phones, in millimetres from the upper left corner.
/// </summary>
/// <param name="Known">False for the usual place, the middle of the back, when the phone does not say.</param>
public sealed record AntennaSpot(double X, double Y, bool Known = true)
{
    public static AntennaSpot Usual { get; } = new(0.5, 0.5, Known: false);

    /// <summary>The first antenna that lies on the phone; some phones report a size or a place of zero.</summary>
    public static AntennaSpot Of(int widthMm, int heightMm, IEnumerable<(int X, int Y)>? antennas) =>
        widthMm > 0 && heightMm > 0 && antennas is not null
            ? antennas.Where(a => a.X > 0 && a.Y > 0 && a.X < widthMm && a.Y < heightMm)
                .Select(a => new AntennaSpot((double)a.X / widthMm, (double)a.Y / heightMm)).FirstOrDefault() ?? Usual
            : Usual;

    /// <summary>top, middle or bottom, for the words beside the picture.</summary>
    public string Part => Y < 0.37 ? "top" : Y > 0.63 ? "bottom" : "middle";
}
