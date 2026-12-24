using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Vnti.Simulation.Api;

/// <summary>
/// ADR-076: drawn portraits for the simulated identity checks, so the officers' pages have a passport photo and a selfie
/// to show without a real person's picture anywhere. The passport number decides the look, so one traveller always has
/// the same face; the selfie is the same face on another background, and a different one for the outcomes in which
/// another person sits in front of the camera.
/// </summary>
public static class SyntheticPortrait
{
    private const int Width = 240;
    private const int Height = 320;

    private static readonly (byte R, byte G, byte B)[] Skin = [(241, 206, 178), (224, 180, 144), (198, 146, 108), (158, 108, 76), (116, 76, 52), (84, 56, 40)];
    private static readonly (byte R, byte G, byte B)[] Hair = [(28, 24, 22), (58, 40, 28), (92, 64, 40), (120, 116, 112)];
    private static readonly (byte R, byte G, byte B)[] Clothes = [(37, 65, 104), (92, 46, 58), (44, 92, 82), (74, 74, 88), (128, 94, 48)];

    public static byte[] Passport(string number) => Draw(number, (226, 232, 240), 0);

    /// <param name="seed">Changes the background and the position a little, so two captures of one person differ.</param>
    public static byte[] Selfie(string number, string seed, bool otherPerson)
    {
        var tint = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
        return Draw(otherPerson ? number + "|other" : number, ((byte)(150 + (tint[0] % 50)), (byte)(165 + (tint[1] % 50)), (byte)(175 + (tint[2] % 50))), (tint[3] % 17) - 8);
    }

    private static byte[] Draw(string identity, (byte R, byte G, byte B) background, int shift)
    {
        var look = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        var skin = Skin[look[0] % Skin.Length];
        var hair = Hair[look[1] % Hair.Length];
        var clothes = Clothes[look[2] % Clothes.Length];
        var faceWidth = 56 + (look[3] % 12);
        var faceHeight = 74 + (look[4] % 12);
        var longHair = look[5] % 2 == 0;
        var beard = !longHair && look[6] % 2 == 0;
        var cx = (Width / 2) + shift;
        const int cy = 140;
        var image = new (byte R, byte G, byte B)[Width * Height];
        Array.Fill(image, background);

        Ellipse(cx, 335, 104, 92, clothes);
        if (longHair)
        {
            Ellipse(cx, cy + 14, faceWidth + 20, faceHeight + 30, hair);
        }

        Ellipse(cx, 224, 25, 40, Shade(skin, 0.88));
        Ellipse(cx, cy - 12, faceWidth + 7, faceHeight + 5, hair);
        Ellipse(cx, cy + 6, faceWidth, faceHeight, skin);
        Ellipse(cx, cy - faceHeight + 14, faceWidth - 8, 22, hair);
        if (beard)
        {
            Ellipse(cx, cy + faceHeight - 20, faceWidth - 14, 26, hair);
            Ellipse(cx, cy + faceHeight - 34, faceWidth - 24, 20, skin);
        }

        foreach (var side in new[] { -1, 1 })
        {
            Ellipse(cx + (side * 23), cy - 2, 10, 6, (250, 250, 250));
            Ellipse(cx + (side * 23), cy - 2, 5, 5, (46, 34, 28));
            Ellipse(cx + (side * 23), cy - 17, 13, 3, hair);
        }

        Ellipse(cx, cy + 20, 6, 11, Shade(skin, 0.86));
        Ellipse(cx, cy + 43, 17, 5, (168, 84, 80));
        return Png(image);

        void Ellipse(int x0, int y0, int rx, int ry, (byte R, byte G, byte B) colour)
        {
            for (var y = Math.Max(0, y0 - ry); y < Math.Min(Height, y0 + ry); y++)
            {
                for (var x = Math.Max(0, x0 - rx); x < Math.Min(Width, x0 + rx); x++)
                {
                    var (dx, dy) = ((x - x0) / (double)rx, (y - y0) / (double)ry);
                    if ((dx * dx) + (dy * dy) <= 1)
                    {
                        image[(y * Width) + x] = colour;
                    }
                }
            }
        }
    }

    private static (byte R, byte G, byte B) Shade((byte R, byte G, byte B) c, double by) => ((byte)(c.R * by), (byte)(c.G * by), (byte)(c.B * by));

    /// <summary>An 8-bit RGB PNG (ISO/IEC 15948): signature, IHDR, one IDAT, IEND.</summary>
    private static byte[] Png((byte R, byte G, byte B)[] image)
    {
        using var data = new MemoryStream();
        using (var zlib = new ZLibStream(data, CompressionLevel.Fastest, leaveOpen: true))
        {
            var row = new byte[1 + (Width * 3)]; // filter 0, then the pixels
            for (var y = 0; y < Height; y++)
            {
                for (var x = 0; x < Width; x++)
                {
                    (row[1 + (x * 3)], row[2 + (x * 3)], row[3 + (x * 3)]) = image[(y * Width) + x];
                }

                zlib.Write(row);
            }
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
        (header[8], header[9]) = (8, 2);
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", data.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream png, string type, byte[] content)
    {
        var body = new byte[4 + content.Length];
        Encoding.ASCII.GetBytes(type, body);
        content.CopyTo(body, 4);
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, content.Length);
        png.Write(number);
        png.Write(body);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc32(body));
        png.Write(number);
    }

    private static uint Crc32(byte[] bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) == 1 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }
}
