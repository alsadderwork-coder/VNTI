using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Common;
using Vnti.Infra.Security;
using System.Security.Cryptography;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Identity;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Storage;

namespace Vnti.Infra.Services.Travellers;

/// <param name="Kind">passport or live.</param>
public sealed record FacePhotoView(string Kind, DateTimeOffset TakenAt);

/// <summary>
/// ADR-076: the traveller's passport photo and latest live selfie at the home service, encrypted like every document
/// (ADR-058) and erased with the profile. Only a check whose liveness and face match passed leaves photos here. They
/// go to a destination with an application or a trip the traveller consented to, and to this country's own reviewers.
/// </summary>
public sealed class SvcFacePhotos(UnitOfWork vault, SvcAudit vaultAudit, FieldProtector protector, DocumentContent documents, TimeProvider timeProvider)
{
    /// <summary>How long the home service keeps the selfie of a trip; the destination keeps its copy with the case.</summary>
    public static readonly TimeSpan TripLifetime = TimeSpan.FromDays(90);

    /// <summary>Replaces the profile's photos with the ones of a passed identity check.</summary>
    public async Task KeepAsync(Guid travellerId, IdentityVerificationResult result, CancellationToken cancellationToken)
    {
        if (!Passed(result))
        {
            return;
        }

        await SaveAsync(travellerId, FacePhotos.Passport, result.Photos?.Passport, cancellationToken);
        await SaveAsync(travellerId, FacePhotos.Live, result.Photos?.Live, cancellationToken);
    }

    /// <summary>Keeps the selfie of a trip clearance, and gives it for the message to the destination. Null when the provider gave none.</summary>
    public async Task<AttachmentV1?> KeepForTripAsync(Guid travellerId, Guid tripId, byte[]? live, CancellationToken cancellationToken) =>
        await SaveAsync(travellerId, FacePhotos.Trip(tripId), live, cancellationToken) ? ToMessage(await FindAsync(travellerId, FacePhotos.Trip(tripId), cancellationToken), live!) : null;

    /// <summary>ADR-087: the kept selfie of a trip that waited for its entry right, for the message sent now.</summary>
    public async Task<AttachmentV1?> ForTripAsync(Guid travellerId, Guid tripId, CancellationToken cancellationToken) =>
        await FindAsync(travellerId, FacePhotos.Trip(tripId), cancellationToken) is { } row && await ContentAsync(row, cancellationToken) is { } content ? ToMessage(row, content) : null;

    /// <summary>ADR-079: keeps the picture of the page of a passport without a chip. False when it is not a JPEG or PNG within the limit.</summary>
    public Task<bool> KeepPageAsync(Guid travellerId, Guid documentId, byte[] image, CancellationToken cancellationToken) =>
        SaveAsync(travellerId, FacePhotos.Page(documentId), image, cancellationToken);

    public async Task<byte[]?> PageAsync(Guid travellerId, Guid documentId, CancellationToken cancellationToken) =>
        await FindAsync(travellerId, FacePhotos.Page(documentId), cancellationToken) is { } row ? await ContentAsync(row, cancellationToken) : null;

    /// <summary>A replaced or removed passport takes its page picture with it.</summary>
    public Task RemovePageAsync(Guid travellerId, Guid documentId, CancellationToken cancellationToken) =>
        SaveAsync(travellerId, FacePhotos.Page(documentId), null, cancellationToken);

    /// <summary>The passports of the travellers that have a page picture.</summary>
    public async Task<HashSet<Guid>> PagesAsync(IReadOnlyCollection<Guid> travellerIds, CancellationToken cancellationToken)
    {
        var pages = FacePhotos.Page(Guid.Empty)[..^32];
        var codes = await vault.Session.Query<TravellerAttachment>().Where(a => travellerIds.Contains(a.TravellerId) && a.RequirementCode.StartsWith(pages)).Select(a => a.RequirementCode).ToListAsync(cancellationToken);
        return [.. codes.Select(FacePhotos.PageOf).OfType<Guid>()];
    }

    /// <summary>The photos an application carries, as they are now.</summary>
    public async Task<IReadOnlyList<AttachmentV1>?> ForPackageAsync(Guid travellerId, CancellationToken cancellationToken)
    {
        var photos = new List<AttachmentV1>();
        foreach (var code in new[] { FacePhotos.Passport, FacePhotos.Live })
        {
            if (await FindAsync(travellerId, code, cancellationToken) is { } row && await ContentAsync(row, cancellationToken) is { } content)
            {
                photos.Add(ToMessage(row, content)!);
            }
        }

        return photos.Count == 0 ? null : photos;
    }

    /// <summary>The photos each of the travellers has.</summary>
    public async Task<ILookup<Guid, FacePhotoView>> ListAsync(IReadOnlyCollection<Guid> travellerIds, CancellationToken cancellationToken)
    {
        var rows = travellerIds.Count == 0 ? [] : await vault.Session.Query<TravellerAttachment>()
            .Where(a => travellerIds.Contains(a.TravellerId) && (a.RequirementCode == FacePhotos.Passport || a.RequirementCode == FacePhotos.Live) && (a.ContentProtected != null || a.ContentKey != null))
            .Select(a => new { a.TravellerId, a.RequirementCode, a.UploadedAt }).ToListAsync(cancellationToken);
        return rows.ToLookup(r => r.TravellerId, r => new FacePhotoView(FacePhotos.KindOf(r.RequirementCode), r.UploadedAt));
    }

    /// <summary>One photo, for its owner (<paramref name="purpose"/> null) or for a reviewer of this country, whose opening is audited.</summary>
    public async Task<(string MediaType, byte[] Content)> OpenAsync(Guid travellerId, string code, string actor, string? purpose, CancellationToken cancellationToken)
    {
        if (await FindAsync(travellerId, code, cancellationToken) is not { } row || await ContentAsync(row, cancellationToken) is not { } content)
        {
            throw ServiceProblemException.NotFound("photo");
        }

        if (purpose is not null)
        {
            await vaultAudit.AppendAsync(vault.Session, new AuditEntry(actor, "profile.photo-opened", AuditOutcomes.Succeeded, TargetType: nameof(Traveller), TargetId: travellerId.ToString(), Reason: FacePhotos.KindOf(code), Purpose: purpose), cancellationToken);
        }

        return (row.MediaType, content);
    }

    /// <summary>
    /// ADR-096: the photo on the card: the one of the passport's chip, else the live one of the identity check. The picture
    /// cut out of the page of a passport whose chip was not read is never used (ADR-079).
    /// </summary>
    public async Task<string?> CardPhotoAsync(Guid travellerId, TravelDocument? passport, CancellationToken cancellationToken)
    {
        var kept = (await ListAsync([travellerId], cancellationToken))[travellerId].Select(p => p.Kind).ToList();
        var fromChip = passport is { WithoutChip: false, ChipUnreadable: false } && FacePhotos.ChipWasRead(passport.ChipStatus);
        return fromChip && kept.Contains("passport") ? "passport" : kept.Contains("live") ? "live" : null;
    }

    /// <summary>passport or live, as the address names it.</summary>
    public static string CodeOf(string kind) => kind switch
    {
        "passport" => FacePhotos.Passport,
        "live" => FacePhotos.Live,
        _ => throw ServiceProblemException.NotFound("photo"),
    };

    /// <summary>Removes trip selfies older than <see cref="TripLifetime"/>. Run by the home jobs worker.</summary>
    public async Task<int> PurgeTripsAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow() - TripLifetime;
        var tripCodes = FacePhotos.Trip(Guid.Empty)[..^32];
        var stale = await vault.Session.Query<TravellerAttachment>().Where(a => a.RequirementCode.StartsWith(tripCodes) && a.UploadedAt < cutoff).ToListAsync(cancellationToken);
        foreach (var row in stale)
        {
            await documents.RemoveAsync(row, cancellationToken);
            await vault.Session.DeleteAsync(row, cancellationToken);
        }

        return stale.Count;
    }

    private static bool Passed(IdentityVerificationResult result) =>
        new[] { nameof(EvidenceKind.Liveness), nameof(EvidenceKind.FaceMatch) }.All(kind => result.Evidence.Any(e => e.Kind == kind && e.Outcome == nameof(EvidenceOutcome.Passed)));

    /// <summary>Stores one photo in place of the previous one. An absent or unreadable picture removes the old one: it would show another check.</summary>
    private async Task<bool> SaveAsync(Guid travellerId, string code, byte[]? image, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        foreach (var old in await session.Query<TravellerAttachment>().Where(a => a.TravellerId == travellerId && a.RequirementCode == code).ToListAsync(cancellationToken))
        {
            await documents.RemoveAsync(old, cancellationToken);
            await session.DeleteAsync(old, cancellationToken);
        }

        if (image is null || FacePhotos.MediaTypeOf(image, FacePhotos.PageOf(code) is null ? FacePhotos.MaxBytes : FacePhotos.MaxPageBytes) is not { } mediaType)
        {
            return false;
        }

        var row = TravellerAttachment.Create(Guid.CreateVersion7(), travellerId, SvcAttachments.Shared, SvcAttachments.Shared, code, FacePhotos.FileNameOf(code, mediaType), mediaType, image.Length, Convert.ToHexStringLower(SHA256.HashData(image)), timeProvider.GetUtcNow());
        await documents.SetAsync(row, DocumentContent.TravellerAttachments, protector.Protect(Convert.ToBase64String(image)), cancellationToken);
        await session.SaveAsync(row, cancellationToken);
        await session.FlushAsync(cancellationToken);
        return true;
    }

    private Task<TravellerAttachment?> FindAsync(Guid travellerId, string code, CancellationToken cancellationToken) =>
        vault.Session.Query<TravellerAttachment>().Where(a => a.TravellerId == travellerId && a.RequirementCode == code).OrderByDescending(a => a.UploadedAt).FirstOrDefaultAsync(cancellationToken)!;

    private async Task<byte[]?> ContentAsync(TravellerAttachment row, CancellationToken cancellationToken) =>
        await documents.GetAsync(row, cancellationToken) is { } stored ? Convert.FromBase64String(protector.Unprotect(stored)) : null;

    private static AttachmentV1? ToMessage(TravellerAttachment? row, byte[] content) =>
        row is null ? null : new(row.RequirementCode, row.FileName, row.MediaType, row.SizeBytes, row.Sha256, Convert.ToBase64String(content));
}
