using System.Security.Cryptography;
using Vnti.Core.Services.Messaging;

namespace Vnti.Core.Services.Identity;

/// <summary>
/// ADR-076: the two pictures officers compare with the person: the photo in the passport and the live selfie of the
/// identity check, plus the selfie of each trip clearance. They are photos to look at, never biometric templates. They
/// are kept as documents under the reserved codes below; the colon keeps them apart from every document type a country
/// can define (<see cref="Catalogue.AttachmentRequirement"/> codes have none).
/// </summary>
public static class FacePhotos
{
    public const string Passport = "face:passport";
    public const string Live = "face:live";
    private const string Prefix = "face:";
    private const string TripPrefix = "face:trip:";

    private const string PagePrefix = "face:page:";

    /// <summary>The disclosed-field name under which the consent records the photos.</summary>
    public const string DisclosedField = "applicant.photos";

    /// <summary>One photo. Passport photos are usually 15 to 60 KB and a cropped selfie about the same.</summary>
    public const int MaxBytes = 1024 * 1024;

    /// <summary>One picture of a passport page (ADR-079). It also travels to the face check in one internal message of at most 4 MB.</summary>
    public const int MaxPageBytes = 3 * 1024 * 1024;

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The code of a trip's selfie; <paramref name="tripId"/> is the trip at home, or the trip check at the destination.</summary>
    public static string Trip(Guid tripId) => $"{TripPrefix}{tripId:N}";

    /// <summary>
    /// ADR-079: the picture of the page of a passport without a chip, for the officers of the home country only. It has a
    /// code of this family so that no list, package or upload treats it as a document of the traveller.
    /// </summary>
    public static string Page(Guid documentId) => $"{PagePrefix}{documentId:N}";

    /// <summary>The passport a page picture shows; null for the other photos.</summary>
    public static Guid? PageOf(string code) => code.StartsWith(PagePrefix, StringComparison.Ordinal) && Guid.TryParseExact(code[PagePrefix.Length..], "N", out var id) ? id : null;

    /// <summary>Whether the passport photo of an identity check came from the chip; otherwise it was cut out of the page.</summary>
    public static bool ChipWasRead(Domain.Enums.ChipStatus status) => status is Domain.Enums.ChipStatus.Verified or Domain.Enums.ChipStatus.Failed or Domain.Enums.ChipStatus.Unverifiable;

    public static bool IsPhoto(string code) => code.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>What an officer's page calls the photo: passport, live or trip.</summary>
    public static string KindOf(string code) => code switch { Passport => "passport", Live => "live", _ when PageOf(code) is not null => "page", _ => "trip" };

    /// <summary>The trip a trip selfie belongs to; null for the other photos.</summary>
    public static Guid? TripOf(string code) => code.StartsWith(TripPrefix, StringComparison.Ordinal) && Guid.TryParseExact(code[TripPrefix.Length..], "N", out var id) ? id : null;

    /// <summary>The format by content. Null for one a browser does not show (JPEG 2000 from some chips) or a file over the limit.</summary>
    public static string? MediaTypeOf(ReadOnlySpan<byte> image, int maxBytes = MaxBytes) =>
        image.Length == 0 || image.Length > maxBytes ? null
        : image.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg"
        : image.StartsWith(Png) ? "image/png"
        : null;

    public static string FileNameOf(string code, string mediaType) => $"{KindOf(code)}-photo.{(mediaType == "image/png" ? "png" : "jpg")}";

    /// <summary>
    /// The content of a photo another country's service sent; null when it is not one of <paramref name="codes"/>, not a
    /// picture, or damaged. A bad photo never stops an application or a trip: the officer sees that there is none.
    /// </summary>
    public static byte[]? Accept(AttachmentV1? photo, params ReadOnlySpan<string> codes)
    {
        if (photo?.ContentBase64 is null || !codes.Contains(photo.Code) || photo.ContentBase64.Length > (MaxBytes * 4 / 3) + 4)
        {
            return null;
        }

        try
        {
            var content = Convert.FromBase64String(photo.ContentBase64);
            return MediaTypeOf(content) == photo.MediaType && content.Length == photo.SizeBytes && string.Equals(Convert.ToHexStringLower(SHA256.HashData(content)), photo.Sha256, StringComparison.Ordinal)
                ? content
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
