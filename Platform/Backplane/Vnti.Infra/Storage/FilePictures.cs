using PDFtoImage;
using SkiaSharp;

namespace Vnti.Infra.Storage;

/// <summary>
/// ADR-098: a small JPEG of a received document for the case page: the first page of a PDF, or the photo itself.
/// Documents come from travellers, so the sizes are checked before anything is drawn, and only two are drawn at a time.
/// </summary>
public static class FilePictures
{
    public const string MediaType = "image/jpeg";
    public const int Width = 480;
    private const int MaxHeight = 1440;
    private const long MaxPixels = 60_000_000;
    private const int Quality = 78;
    private static readonly SemaphoreSlim Gate = new(2, 2);

    /// <summary>Null when no picture can be made of it: the page then shows the icon of the file type.</summary>
    public static async Task<byte[]?> MakeAsync(byte[] content, string mediaType, CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            using var picture = mediaType == "application/pdf" ? FirstPage(content) : Photo(content);
            if (picture is null)
            {
                return null;
            }

            using var data = picture.Encode(SKEncodedImageFormat.Jpeg, Quality);
            return data?.ToArray();
        }
        catch (Exception e) when (e is not OperationCanceledException and not OutOfMemoryException)
        {
            // A damaged or protected file is not a fault of the case page.
            return null;
        }
        finally
        {
            Gate.Release();
        }
    }

    private static SKBitmap? FirstPage(byte[] content)
    {
#pragma warning disable CA1416 // The services run on Linux (containers) and Windows (development); both are supported.
        var page = Conversion.GetPageSize(content, page: 0);
        if (page.Width <= 0 || page.Height <= 0 || page.Height / page.Width * Width > MaxHeight)
        {
            return null;
        }

        return Conversion.ToImage(content, page: 0, options: new RenderOptions(Width: Width, WithAnnotations: true, WithFormFill: true, WithAspectRatio: true));
#pragma warning restore CA1416
    }

    private static SKBitmap? Photo(byte[] content)
    {
        using var stream = new SKMemoryStream(content);
        using var codec = SKCodec.Create(stream);
        if (codec is null || (long)codec.Info.Width * codec.Info.Height is <= 0 or > MaxPixels)
        {
            return null;
        }

        using var full = SKBitmap.Decode(codec);
        if (full is null)
        {
            return null;
        }

        using var upright = Upright(full, codec.EncodedOrigin);
        var source = upright ?? full;
        var scale = Math.Min(1d, Math.Min((double)Width / source.Width, (double)MaxHeight / source.Height));
        return source.Resize(new SKImageInfo(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale))), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
    }

    /// <summary>A phone stores a photo as the sensor saw it and only notes how it was held; null when it already stands upright.</summary>
    private static SKBitmap? Upright(SKBitmap photo, SKEncodedOrigin origin)
    {
        var degrees = origin switch { SKEncodedOrigin.RightTop => 90, SKEncodedOrigin.BottomRight => 180, SKEncodedOrigin.LeftBottom => 270, _ => 0 };
        if (degrees == 0)
        {
            return null;
        }

        var turned = degrees == 180 ? new SKBitmap(photo.Width, photo.Height) : new SKBitmap(photo.Height, photo.Width);
        using var canvas = new SKCanvas(turned);
        canvas.Translate(turned.Width / 2f, turned.Height / 2f);
        canvas.RotateDegrees(degrees);
        canvas.Translate(-photo.Width / 2f, -photo.Height / 2f);
        canvas.DrawBitmap(photo, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
        return turned;
    }
}
