using Vnti.Wallet.App.Pages;

namespace Vnti.Wallet.App.Services;

/// <summary>A file the traveller chose or photographed, read into memory.</summary>
internal sealed record PickedFile(string Name, string MediaType, byte[] Content);

/// <summary>Choosing a file, a picture or a new photo; a photo's place and time (EXIF) are never kept.</summary>
internal static class PickedFiles
{
    /// <summary>The longest side of a passport page picture: about 480 dots per inch on a page of 125 mm (as in the portal).</summary>
    private const int LongestSide = 2400;

    /// <summary>Asks where the file comes from, then reads it. Null when the traveller changed their mind.</summary>
    public static async Task<PickedFile?> AskAsync(Page page, string title, IReadOnlyList<string> accepted, bool page2400 = false)
    {
        var camera = L.T("app.file.camera");
        var gallery = L.T("app.file.gallery");
        var files = L.T("app.file.files");
        List<string> ways = [];
        if (accepted.Contains("image/jpeg") && MediaPicker.Default.IsCaptureSupported)
        {
            ways.Add(camera);
        }

        if (accepted.Contains("image/jpeg") || accepted.Contains("image/png"))
        {
            ways.Add(gallery);
        }

        if (accepted.Contains("application/pdf"))
        {
            ways.Add(files);
        }

        var way = await page.DisplayActionSheetAsync(title, L.T("ui.cancel"), null, L.Direction, [.. ways]);
        if (way == camera)
        {
            return await ReadAsync(await MediaPicker.Default.CapturePhotoAsync(Options(title, page2400)), delete: true);
        }

        if (way == gallery)
        {
            return await ReadAsync((await MediaPicker.Default.PickPhotosAsync(Options(title, page2400))).FirstOrDefault());
        }

        return way == files ? await ReadAsync(await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = title, FileTypes = Types(accepted) })) : null;
    }

    private static MediaPickerOptions Options(string title, bool smaller)
    {
        var options = new MediaPickerOptions { Title = title, RotateImage = true, PreserveMetaData = false, CompressionQuality = 85 };
        if (smaller)
        {
            options.MaximumWidth = options.MaximumHeight = LongestSide;
        }

        return options;
    }

    private static async Task<PickedFile?> ReadAsync(FileResult? file, bool delete = false)
    {
        if (file is null)
        {
            return null;
        }

        byte[] content;
        await using (var stream = await file.OpenReadAsync())
        {
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            content = buffer.ToArray();
        }

        if (delete && File.Exists(file.FullPath))
        {
            // The camera's copy is the app's own; the document goes only to the service.
            File.Delete(file.FullPath);
        }

        return new PickedFile(file.FileName, MediaTypeOf(content, file), content);
    }

    /// <summary>The type by the first bytes, because a picture made smaller can change its type but not its name.</summary>
    private static string MediaTypeOf(byte[] content, FileResult file) => content switch
    {
        [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
        [0x89, 0x50, 0x4E, 0x47, ..] => "image/png",
        [0x25, 0x50, 0x44, 0x46, ..] => "application/pdf",
        _ => string.IsNullOrEmpty(file.ContentType) ? "application/octet-stream" : file.ContentType,
    };

    private static FilePickerFileType Types(IReadOnlyList<string> accepted) => new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        [DevicePlatform.Android] = accepted,
        [DevicePlatform.iOS] = accepted.Select(m => m switch { "application/pdf" => "com.adobe.pdf", "image/png" => "public.png", _ => "public.jpeg" }),
    });

    public static string Short(string mediaType) => mediaType switch
    {
        "application/pdf" => "PDF",
        "image/jpeg" => "JPEG",
        "image/png" => "PNG",
        _ => mediaType,
    };

    public static string Names(IEnumerable<string> mediaTypes) => L.Join(mediaTypes.Select(Short));
}
