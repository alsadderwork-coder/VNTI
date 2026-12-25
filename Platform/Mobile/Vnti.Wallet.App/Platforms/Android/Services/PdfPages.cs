using Android.Graphics;
using Android.Graphics.Pdf;
using Android.OS;

namespace Vnti.Wallet.App.Droid;

/// <summary>Draws the pages of a PDF as pictures with Android's own renderer (no viewer app, no library).</summary>
internal static class PdfPages
{
    private const int Width = 1080;
    private const int MostPages = 20;

    /// <summary>The pages, or none when the file cannot be opened (damaged, or protected by a password).</summary>
    public static IReadOnlyList<byte[]> Draw(byte[] content)
    {
        // The renderer reads from a file it can move in. The copy stays in the app's private cache and goes at once.
        var path = System.IO.Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, content);
        try
        {
            using var file = ParcelFileDescriptor.Open(new Java.IO.File(path), ParcelFileMode.ReadOnly)!;
            using var document = new PdfRenderer(file);
            var pages = new List<byte[]>();
            for (var i = 0; i < Math.Min(document.PageCount, MostPages); i++)
            {
                using var page = document.OpenPage(i)!;
                using var picture = Bitmap.CreateBitmap(Width, Math.Max(1, Width * page.Height / Math.Max(1, page.Width)), Bitmap.Config.Argb8888!)!;
                picture.EraseColor(global::Android.Graphics.Color.White);
                page.Render(picture, null, null, PdfRenderMode.ForDisplay);
                page.Close();
                using var png = new MemoryStream();
                picture.Compress(Bitmap.CompressFormat.Png!, 100, png);
                picture.Recycle();
                pages.Add(png.ToArray());
            }

            return pages;
        }
        catch (Exception e) when (e is Java.IO.IOException or Java.Lang.SecurityException or System.IO.IOException)
        {
            return [];
        }
        finally
        {
            File.Delete(path);
        }
    }
}
