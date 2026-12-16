using System.Security.Cryptography;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.EventHandlers;
using Vnti.Infra.Integration;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Attachments;

public sealed record AttachmentUpload(string Destination, string ProductCode, string RequirementCode, string FileName, string MediaType, string ContentBase64);

public sealed record TravellerAttachmentView(Guid Id, string Destination, string ProductCode, string RequirementCode, string FileName, string MediaType, int SizeBytes, Guid? DraftId, DateTimeOffset UploadedAt, DateTimeOffset? SentAt, string? ScanVerdict = null);

/// <summary>O14: which scanner the home service uses for uploads and whether an upload may be stored unscanned.</summary>
public sealed class AttachmentScanOptions
{
    public const string Section = "Attachments";

    /// <summary><c>none</c> (pilot default) or <c>simulator</c>; a country's Business project may register its own engine.</summary>
    public string Scanner { get; set; } = "none";

    /// <summary>When true, a file is refused unless the scanner says it is clean (scanner unavailable or not configured).</summary>
    public bool RequireScan { get; set; }
}

/// <summary>
/// Documents a traveller attaches to an application (ADR-040 decision 3). Each upload is for one destination's
/// service, checked against that service's published requirement (format by content, size), stored encrypted
/// and listed only to its owner. It leaves the vault only in the package of the application it is sent with.
/// </summary>
public sealed class SvcAttachments(
    UnitOfWork vault,
    SvcAudit vaultAudit,
    SvcProfile profiles,
    SvcCatalogue catalogue,
    FieldProtector protector,
    TimeProvider timeProvider,
    IDocumentScanner scanner,
    AttachmentScanOptions scanOptions)
{
    /// <summary>Everything one application may carry, after decoding.</summary>
    public const int MaxBytesPerApplication = 10 * 1024 * 1024;

    /// <summary>How long an upload that was never sent is kept.</summary>
    public static readonly TimeSpan UnsentLifetime = TimeSpan.FromDays(7);

    private static readonly Dictionary<string, byte[][]> Signatures = new(StringComparer.Ordinal)
    {
        ["application/pdf"] = ["%PDF-"u8.ToArray()],
        ["image/jpeg"] = [[0xFF, 0xD8, 0xFF]],
        ["image/png"] = [[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]],
    };

    public async Task<TravellerAttachmentView> UploadAsync(Guid accountId, AttachmentUpload upload, CancellationToken cancellationToken)
    {
        var destination = (upload.Destination ?? string.Empty).Trim().ToUpperInvariant();
        var product = await catalogue.FindCurrentAsync(destination, upload.ProductCode ?? string.Empty, cancellationToken)
            ?? throw ServiceProblemException.Invalid("product", $"{destination} does not offer {upload.ProductCode}");
        var requirement = product.Publication.Attachments?.FirstOrDefault(a => a.Code == upload.RequirementCode)
            ?? throw ServiceProblemException.Invalid("requirement", $"{destination} does not ask for '{upload.RequirementCode}' for {product.ProductCode}");

        byte[] content;
        try
        {
            content = Convert.FromBase64String(upload.ContentBase64 ?? string.Empty);
        }
        catch (FormatException)
        {
            throw ServiceProblemException.Invalid("content", "base64 content expected");
        }

        var mediaType = (upload.MediaType ?? string.Empty).Trim().ToLowerInvariant();
        if (content.Length == 0 || content.Length > requirement.MaxSizeKb * 1024)
        {
            throw ServiceProblemException.Invalid("content", $"the file must be at most {requirement.MaxSizeKb} KB");
        }

        // Checked by content, not by name or the declared type alone.
        if (!requirement.AcceptedMediaTypes.Contains(mediaType) || !Signatures.TryGetValue(mediaType, out var signatures) || !signatures.Any(sig => content.AsSpan().StartsWith(sig)))
        {
            throw ServiceProblemException.Invalid("mediaType", $"upload {string.Join(", ", requirement.AcceptedMediaTypes.Select(Short))}");
        }

        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);

        // O14: the country's malware scanner sees the file before it is stored. An infected file is refused and never
        // kept; an unreachable scanner refuses only where the country requires a clean verdict.
        DocumentScanResult scan;
        try
        {
            scan = await scanner.ScanAsync(content, mediaType, cancellationToken);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or TimeoutException)
        {
            scan = new DocumentScanResult(ScanVerdicts.Unavailable, scanner.Engine, e.GetType().Name);
        }

        if (scan.Verdict == ScanVerdicts.Infected)
        {
            throw ServiceProblemException.Invalid("content", "this file was refused by the malware check; upload a clean copy");
        }

        if (scanOptions.RequireScan && scan.Verdict != ScanVerdicts.Clean)
        {
            throw ServiceProblemException.Conflict("scanner-unavailable", "documents cannot be checked right now; try again later");
        }

        var now = timeProvider.GetUtcNow();
        var name = Path.GetFileName(upload.FileName ?? "document");
        name = string.IsNullOrWhiteSpace(name) ? "document" : name.Length > 120 ? name[..120] : name;
        var attachment = TravellerAttachment.Create(Guid.CreateVersion7(), traveller.Id, destination, product.ProductCode, requirement.Code, name, mediaType, content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), now);
        attachment.ContentProtected = protector.Protect(Convert.ToBase64String(content));
        attachment.ScanVerdict = scan.Verdict;
        attachment.ScanEngine = scan.Engine;

        // One unsent file per requirement: a new upload replaces the previous one.
        var session = vault.Session;
        foreach (var previous in await session.Query<TravellerAttachment>()
            .Where(a => a.TravellerId == traveller.Id && a.Destination == destination && a.ProductCode == product.ProductCode && a.RequirementCode == requirement.Code && a.DraftId == null)
            .ToListAsync(cancellationToken))
        {
            await session.DeleteAsync(previous, cancellationToken);
        }

        await session.SaveAsync(attachment, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "attachment.uploaded", AuditOutcomes.Succeeded, destination, TargetType: nameof(TravellerAttachment), TargetId: attachment.Id.ToString(), Reason: $"{product.ProductCode}/{requirement.Code}, {content.Length} bytes"), cancellationToken);
        return ToView(attachment);
    }

    /// <summary>Unsent uploads by default; one application's documents with a draft id; every sent document with <paramref name="sent"/>.</summary>
    public async Task<IReadOnlyList<TravellerAttachmentView>> ListAsync(Guid accountId, Guid? draftId, CancellationToken cancellationToken, bool sent = false)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var query = vault.Session.Query<TravellerAttachment>().Where(a => a.TravellerId == traveller.Id);
        query = draftId is { } id ? query.Where(a => a.DraftId == id) : sent ? query.Where(a => a.DraftId != null) : query.Where(a => a.DraftId == null);
        return (await query.OrderBy(a => a.Destination).ThenBy(a => a.ProductCode).ThenBy(a => a.RequirementCode).ToListAsync(cancellationToken)).Select(ToView).ToList();
    }

    /// <summary>An unsent upload can be removed; a sent one stays with its application.</summary>
    public async Task DeleteAsync(Guid accountId, Guid id, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var attachment = await vault.Session.GetAsync<TravellerAttachment>(id, cancellationToken);
        if (attachment is null || attachment.TravellerId != traveller.Id)
        {
            throw ServiceProblemException.NotFound("attachment");
        }

        if (attachment.DraftId is not null)
        {
            throw ServiceProblemException.Conflict("attachment-sent", "this document was sent with an application and stays with it");
        }

        await vault.Session.DeleteAsync(attachment, cancellationToken);
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(accountId.ToString(), "attachment.deleted", AuditOutcomes.Succeeded, attachment.Destination, TargetType: nameof(TravellerAttachment), TargetId: id.ToString()), cancellationToken);
    }

    /// <summary>
    /// The files an application carries (ADR-040): the traveller's unsent uploads for this destination's service,
    /// or, on renewal, copies of the files sent with the renewed application. Every required document must be there.
    /// Binds the files to the draft; the caller saves the draft first.
    /// </summary>
    public async Task<IReadOnlyList<AttachmentV1>?> TakeForAsync(Traveller traveller, string destination, string productCode, IReadOnlyList<AttachmentRequirement>? requirements, DestinationDraft draft, Guid? renewedDraftId, CancellationToken cancellationToken)
    {
        if (requirements is not { Count: > 0 })
        {
            return null;
        }

        var session = vault.Session;
        var codes = requirements.Select(r => r.Code).ToList();
        var files = await session.Query<TravellerAttachment>()
            .Where(a => a.TravellerId == traveller.Id && a.Destination == destination && a.ProductCode == productCode && a.DraftId == null && codes.Contains(a.RequirementCode))
            .ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (renewedDraftId is { } renewed)
        {
            var previous = await session.Query<TravellerAttachment>().Where(a => a.DraftId == renewed && codes.Contains(a.RequirementCode)).ToListAsync(cancellationToken);
            foreach (var old in previous.Where(p => !files.Any(f => f.RequirementCode == p.RequirementCode) && p.ContentProtected is not null))
            {
                var copy = TravellerAttachment.Create(Guid.CreateVersion7(), traveller.Id, destination, productCode, old.RequirementCode, old.FileName, old.MediaType, old.SizeBytes, old.Sha256, now);
                copy.ContentProtected = old.ContentProtected;
                await session.SaveAsync(copy, cancellationToken);
                files.Add(copy);
            }
        }

        var missing = requirements.Where(r => r.Required && !files.Any(f => f.RequirementCode == r.Code)).ToList();
        if (missing.Count > 0)
        {
            throw ServiceProblemException.Invalid("attachments", $"{destination} needs these documents for {productCode}: {string.Join(", ", missing.Select(m => m.Label.For(null)))}");
        }

        if (files.Sum(f => (long)f.SizeBytes) > MaxBytesPerApplication)
        {
            throw ServiceProblemException.Invalid("attachments", $"the documents for {destination} add up to more than {MaxBytesPerApplication / (1024 * 1024)} MB");
        }

        var sent = new List<AttachmentV1>();
        foreach (var file in files.OrderBy(f => f.RequirementCode, StringComparer.Ordinal))
        {
            file.DraftId = draft.Id;
            file.SentAt = now;
            sent.Add(new AttachmentV1(file.RequirementCode, file.FileName, file.MediaType, file.SizeBytes, file.Sha256, protector.Unprotect(file.ContentProtected!)));
        }

        return sent.Count == 0 ? null : sent;
    }

    /// <summary>Removes uploads that were never sent within <see cref="UnsentLifetime"/>. Run by the home jobs worker.</summary>
    public async Task<int> PurgeUnsentAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow() - UnsentLifetime;
        var stale = await vault.Session.Query<TravellerAttachment>().Where(a => a.DraftId == null && a.UploadedAt < cutoff).ToListAsync(cancellationToken);
        foreach (var attachment in stale)
        {
            await vault.Session.DeleteAsync(attachment, cancellationToken);
        }

        return stale.Count;
    }

    private static string Short(string mediaType) => mediaType switch
    {
        "application/pdf" => "PDF",
        "image/jpeg" => "JPEG",
        "image/png" => "PNG",
        _ => mediaType,
    };

    private static TravellerAttachmentView ToView(TravellerAttachment a) =>
        new(a.Id, a.Destination, a.ProductCode, a.RequirementCode, a.FileName, a.MediaType, a.SizeBytes, a.DraftId, a.UploadedAt, a.SentAt, a.ScanVerdict);
}
