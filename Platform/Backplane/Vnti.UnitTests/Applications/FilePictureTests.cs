using System.Text;
using SkiaSharp;
using Vnti.Infra.Storage;
using Xunit;

namespace Vnti.UnitTests.Applications;

/// <summary>ADR-098: the small picture of a received document.</summary>
public class FilePictureTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A one-page PDF with a filled rectangle in the upper half.</summary>
    private static byte[] Pdf(int width, int height)
    {
        var drawing = $"0 0 1 rg 0 {height / 2} {width} {height / 2} re f";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] /Contents 4 0 R >>",
            $"<< /Length {drawing.Length} >>\nstream\n{drawing}\nendstream",
        ];
        var text = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(text.Length);
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = text.Length;
        text.Append(System.Globalization.CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        offsets.ForEach(o => text.Append(System.Globalization.CultureInfo.InvariantCulture, $"{o:D10} 00000 n \n"));
        text.Append(System.Globalization.CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    [Fact]
    public async Task A_pdf_becomes_a_picture_of_its_first_page()
    {
        var picture = await FilePictures.MakeAsync(Pdf(595, 842), "application/pdf", Ct);

        Assert.NotNull(picture);
        using var bitmap = SKBitmap.Decode(picture);
        Assert.Equal(FilePictures.Width, bitmap.Width);
        Assert.InRange(bitmap.Height, 670, 690);
        Assert.True(bitmap.GetPixel(200, 100).Blue > 200 && bitmap.GetPixel(200, 100).Red < 60, "the drawn half is missing");
        Assert.True(bitmap.GetPixel(200, 600).Red > 240, "the empty half is not white");
    }

    [Fact]
    public async Task A_photo_is_made_smaller_and_keeps_its_shape()
    {
        using var photo = new SKBitmap(2000, 1000);
        photo.Erase(SKColors.Green);
        using var data = photo.Encode(SKEncodedImageFormat.Png, 100);

        var picture = await FilePictures.MakeAsync(data.ToArray(), "image/png", Ct);

        using var bitmap = SKBitmap.Decode(picture!);
        Assert.Equal((480, 240), (bitmap.Width, bitmap.Height));
    }

    [Theory]
    [InlineData("application/pdf")]
    [InlineData("image/jpeg")]
    public async Task A_damaged_file_has_no_picture(string mediaType) =>
        Assert.Null(await FilePictures.MakeAsync(Encoding.ASCII.GetBytes("%PDF-1.4 broken"), mediaType, Ct));

    [Fact]
    public async Task A_page_of_an_extreme_shape_is_not_drawn() =>
        Assert.Null(await FilePictures.MakeAsync(Pdf(10, 14000), "application/pdf", Ct));
}
