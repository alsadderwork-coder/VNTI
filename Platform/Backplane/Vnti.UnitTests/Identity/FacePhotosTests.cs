using System.Security.Cryptography;
using Vnti.Core.Services.Identity;
using Vnti.Core.Services.Messaging;

namespace Vnti.UnitTests.Identity;

/// <summary>ADR-076: which pictures are kept and accepted as photos for officers.</summary>
public sealed class FacePhotosTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    private static AttachmentV1 Photo(string code, byte[] content, string mediaType = "image/jpeg", string? sha256 = null) =>
        new(code, "photo.jpg", mediaType, content.Length, sha256 ?? Convert.ToHexStringLower(SHA256.HashData(content)), Convert.ToBase64String(content));

    [Fact]
    public void The_format_is_read_from_the_content()
    {
        Assert.Equal("image/jpeg", FacePhotos.MediaTypeOf(Jpeg));
        Assert.Equal("image/png", FacePhotos.MediaTypeOf([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0]));
        Assert.Null(FacePhotos.MediaTypeOf([0, 0, 0, 0x0C, 0x6A, 0x50, 0x20, 0x20])); // JPEG 2000: browsers do not show it
        Assert.Null(FacePhotos.MediaTypeOf("<svg/>"u8));
        Assert.Null(FacePhotos.MediaTypeOf([]));
        Assert.Null(FacePhotos.MediaTypeOf([0xFF, 0xD8, 0xFF, .. new byte[FacePhotos.MaxBytes]]));
    }

    [Fact]
    public void A_photo_from_another_country_is_taken_only_when_it_is_what_it_says()
    {
        Assert.Equal(Jpeg, FacePhotos.Accept(Photo(FacePhotos.Passport, Jpeg), FacePhotos.Passport, FacePhotos.Live));
        Assert.Null(FacePhotos.Accept(null, FacePhotos.Passport));
        Assert.Null(FacePhotos.Accept(Photo("bank-statement", Jpeg), FacePhotos.Passport));
        Assert.Null(FacePhotos.Accept(Photo(FacePhotos.Live, Jpeg), FacePhotos.Passport));
        Assert.Null(FacePhotos.Accept(Photo(FacePhotos.Passport, Jpeg, "image/png"), FacePhotos.Passport));
        Assert.Null(FacePhotos.Accept(Photo(FacePhotos.Passport, Jpeg, sha256: new string('0', 64)), FacePhotos.Passport));
        Assert.Null(FacePhotos.Accept(Photo(FacePhotos.Passport, "<html>"u8.ToArray()), FacePhotos.Passport));
        Assert.Null(FacePhotos.Accept(Photo(FacePhotos.Passport, Jpeg) with { ContentBase64 = "***" }, FacePhotos.Passport));
    }

    [Fact]
    public void A_trip_photo_names_its_trip()
    {
        var trip = Guid.NewGuid();
        Assert.Equal(trip, FacePhotos.TripOf(FacePhotos.Trip(trip)));
        Assert.Equal("trip", FacePhotos.KindOf(FacePhotos.Trip(trip)));
        Assert.Null(FacePhotos.TripOf(FacePhotos.Live));
        Assert.True(FacePhotos.IsPhoto(FacePhotos.Live));
        Assert.False(FacePhotos.IsPhoto("passport-copy"));
    }
}
