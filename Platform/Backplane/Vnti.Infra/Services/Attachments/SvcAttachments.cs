using Vnti.Core.Services.Identity;
using System.Security.Cryptography;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Financial;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.EventHandlers;
using Vnti.Infra.Integration;
using Vnti.Infra.Storage;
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

/// <param name="Services">ADR-049: for one upload that serves several chosen services, those services; Destination and ProductCode are then ignored.</param>
/// <summary>O37: one file the traveller sends with an answer: <paramref name="Code"/> is the requested document's code ("rfi-1", ...).</summary>
public sealed record ReplyFile(string Code, string FileName, string MediaType, string ContentBase64);

public sealed record AttachmentUpload(string Destination, string ProductCode, string RequirementCode, string FileName, string MediaType, string ContentBase64, IReadOnlyList<ServiceRef>? Services = null);

/// <summary>A destination's service, as the traveller chose it.</summary>
public sealed record ServiceRef(string Destination, string ProductCode);

/// <summary>
/// ADR-049 decision 3: one document the chosen services ask for, merged by requirement code. Required when any asks
/// for it as required; formats every asking service accepts; the smallest size limit. A document whose services
/// accept no common format is listed once per service instead (<see cref="Shared"/> false).
/// </summary>
public sealed record MergedRequirement(string Code, LocalText Label, LocalText? Hint, bool Required, IReadOnlyList<string> MediaTypes, int MaxSizeKb, IReadOnlyList<ServiceRef> Services, bool Shared);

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
    AttachmentScanOptions scanOptions,
    DocumentContent documents,
    HomeSettings settings)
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

    /// <summary>The '*' destination and product of an upload that serves several services (ADR-049).</summary>
    public const string Shared = "*";

    /// <summary>ADR-049 decision 3: the documents the chosen services ask for, merged by requirement code.</summary>
    public async Task<IReadOnlyList<MergedRequirement>> MergedRequirementsAsync(IReadOnlyList<ServiceRef> services, CancellationToken cancellationToken)
    {
        if (services is not { Count: > 0 and <= SvcSubmissions.MaxDestinationsPerSubmission })
        {
            throw ServiceProblemException.Invalid("services", $"choose 1 to {SvcSubmissions.MaxDestinationsPerSubmission} services");
        }

        var asked = new List<(ServiceRef Service, AttachmentRequirement Requirement)>();
        foreach (var service in services)
        {
            var destination = (service.Destination ?? string.Empty).Trim().ToUpperInvariant();
            var product = await catalogue.FindCurrentAsync(destination, service.ProductCode ?? string.Empty, cancellationToken)
                ?? throw ServiceProblemException.Invalid("product", $"{destination} does not offer {service.ProductCode}");
            foreach (var requirement in product.Publication.Attachments ?? [])
            {
                asked.Add((new ServiceRef(destination, product.ProductCode), requirement));
            }
        }

        return Merge(asked);
    }

    public static IReadOnlyList<MergedRequirement> Merge(IReadOnlyList<(ServiceRef Service, AttachmentRequirement Requirement)> asked)
    {
        var merged = new List<MergedRequirement>();
        foreach (var group in asked.GroupBy(a => a.Requirement.Code, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var items = group.ToList();
            var formats = items.Select(i => (IEnumerable<string>)i.Requirement.AcceptedMediaTypes).Aggregate((a, b) => a.Intersect(b, StringComparer.Ordinal)).ToList();
            if (formats.Count == 0)
            {
                merged.AddRange(items.Select(i => new MergedRequirement(i.Requirement.Code, i.Requirement.Label, i.Requirement.Hint, i.Requirement.Required, i.Requirement.AcceptedMediaTypes, i.Requirement.MaxSizeKb, [i.Service], false)));
                continue;
            }

            var first = items[0].Requirement;
            merged.Add(new MergedRequirement(first.Code, first.Label, first.Hint, items.Any(i => i.Requirement.Required), formats, items.Min(i => i.Requirement.MaxSizeKb), items.Select(i => i.Service).ToList(), items.Count > 1));
        }

        return merged;
    }

    public async Task<TravellerAttachmentView> UploadAsync(Guid accountId, AttachmentUpload upload, CancellationToken cancellationToken)
    {
        string destination;
        string productCode;
        int maxSizeKb;
        IReadOnlyList<string> acceptedMediaTypes;
        string requirementCode;
        if (upload.Services is not { Count: > 0 } && upload.Destination == Shared)
        {
            // ADR-063 (walkthrough item 17): documents are collected in the profile, once, by type. A type is accepted
            // when any member country's current service asks for it, in a format every country asking for it accepts.
            // This country's own home approval may ask too; it is not listed among the services a traveller chooses.
            var homeApproval = await catalogue.HomeApprovalProductAsync(settings.Country, cancellationToken);
            var asking = (await catalogue.ListCurrentAsync(cancellationToken)).Concat(homeApproval is null ? [] : [homeApproval])
                .SelectMany(c => (c.Publication.Attachments ?? []).Where(a => a.Code == upload.RequirementCode).Select(a => (Service: new ServiceRef(c.Destination, c.ProductCode), Requirement: a)))
                .ToList();
            if (asking.Count == 0)
            {
                throw ServiceProblemException.Invalid("requirement", $"no member country asks for '{upload.RequirementCode}'");
            }

            var formats = asking.Select(a => (IEnumerable<string>)a.Requirement.AcceptedMediaTypes).Aggregate((a, b) => a.Intersect(b, StringComparer.Ordinal)).ToList();
            (destination, productCode, maxSizeKb, acceptedMediaTypes, requirementCode) = (Shared, Shared, asking.Min(a => a.Requirement.MaxSizeKb),
                formats.Count > 0 ? formats : asking.SelectMany(a => a.Requirement.AcceptedMediaTypes).Distinct(StringComparer.Ordinal).ToList(), upload.RequirementCode);
        }
        else if (upload.Services is { Count: > 0 } services)
        {
            var merged = (await MergedRequirementsAsync(services, cancellationToken)).FirstOrDefault(m => m.Code == upload.RequirementCode && m.Shared)
                ?? throw ServiceProblemException.Invalid("requirement", $"'{upload.RequirementCode}' is not a document several of the chosen services ask for in a common format: upload it per service");
            (destination, productCode, maxSizeKb, acceptedMediaTypes, requirementCode) = (Shared, Shared, merged.MaxSizeKb, merged.MediaTypes, merged.Code);
        }
        else
        {
            destination = (upload.Destination ?? string.Empty).Trim().ToUpperInvariant();
            var product = await catalogue.FindCurrentAsync(destination, upload.ProductCode ?? string.Empty, cancellationToken)
                ?? throw ServiceProblemException.Invalid("product", $"{destination} does not offer {upload.ProductCode}");
            var requirement = product.Publication.Attachments?.FirstOrDefault(a => a.Code == upload.RequirementCode)
                ?? throw ServiceProblemException.Invalid("requirement", $"{destination} does not ask for '{upload.RequirementCode}' for {product.ProductCode}");
            (productCode, maxSizeKb, acceptedMediaTypes, requirementCode) = (product.ProductCode, requirement.MaxSizeKb, requirement.AcceptedMediaTypes, requirement.Code);
        }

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
        if (content.Length == 0 || content.Length > maxSizeKb * 1024)
        {
            throw ServiceProblemException.Invalid("content", $"the file must be at most {maxSizeKb} KB");
        }

        // Checked by content, not by name or the declared type alone; O14: the country's malware scanner sees the file
        // before it is stored. An infected file is refused and never kept; an unreachable scanner refuses only where the
        // country requires a clean verdict.
        var scan = await CheckContentAsync(content, mediaType, acceptedMediaTypes, cancellationToken);
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);

        var now = timeProvider.GetUtcNow();
        var name = Path.GetFileName(upload.FileName ?? "document");
        name = string.IsNullOrWhiteSpace(name) ? "document" : name.Length > 120 ? name[..120] : name;
        var attachment = TravellerAttachment.Create(Guid.CreateVersion7(), traveller.Id, destination, productCode, requirementCode, name, mediaType, content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), now);
        await documents.SetAsync(attachment, DocumentContent.TravellerAttachments, protector.Protect(Convert.ToBase64String(content)), cancellationToken);
        attachment.ScanVerdict = scan.Verdict;
        attachment.ScanEngine = scan.Engine;

        // One unsent file per requirement: a new upload replaces the previous one.
        var session = vault.Session;
        foreach (var previous in await session.Query<TravellerAttachment>()
            .Where(a => a.TravellerId == traveller.Id && a.Destination == destination && a.ProductCode == productCode && a.RequirementCode == requirementCode && a.DraftId == null)
            .ToListAsync(cancellationToken))
        {
            await documents.RemoveAsync(previous, cancellationToken);
            await session.DeleteAsync(previous, cancellationToken);
        }

        await session.SaveAsync(attachment, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "attachment.uploaded", AuditOutcomes.Succeeded, destination == Shared ? null : destination, TargetType: nameof(TravellerAttachment), TargetId: attachment.Id.ToString(), Reason: $"{productCode}/{requirementCode}, {content.Length} bytes"), cancellationToken);
        return ToView(attachment);
    }

    /// <summary>
    /// O37: the documents the traveller sends with an answer to an information request. Each file is checked by its
    /// content and by the malware check as an upload is, kept with the application (the traveller's record of what was
    /// sent) and returned for the answer to the destination.
    /// </summary>
    public async Task<IReadOnlyList<AttachmentV1>> ReplyFilesAsync(Guid accountId, DestinationDraft draft, IReadOnlyList<ReplyFile> files, CancellationToken cancellationToken)
    {
        if (files.Select(f => f.Code).Distinct(StringComparer.Ordinal).Count() != files.Count)
        {
            throw ServiceProblemException.Invalid("files", "send one file per requested document");
        }

        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var sent = new List<AttachmentV1>();
        long total = 0;
        foreach (var file in files)
        {
            byte[] content;
            try
            {
                content = Convert.FromBase64String(file.ContentBase64 ?? string.Empty);
            }
            catch (FormatException)
            {
                throw ServiceProblemException.Invalid("content", "base64 content expected");
            }

            total += content.Length;
            if (content.Length == 0 || content.Length > InformationReplies.MaxFileBytes || total > InformationReplies.MaxTotalBytes)
            {
                throw ServiceProblemException.Invalid("content", $"each file must be at most {InformationReplies.MaxFileBytes / (1024 * 1024)} MB and all of them at most {InformationReplies.MaxTotalBytes / (1024 * 1024)} MB");
            }

            var mediaType = (file.MediaType ?? string.Empty).Trim().ToLowerInvariant();
            await CheckContentAsync(content, mediaType, InformationReplies.MediaTypes, cancellationToken);
            var name = Path.GetFileName(file.FileName ?? "document");
            name = string.IsNullOrWhiteSpace(name) ? "document" : name.Length > 120 ? name[..120] : name;
            var sha = Convert.ToHexStringLower(SHA256.HashData(content));
            var base64 = Convert.ToBase64String(content);
            var attachment = TravellerAttachment.Create(Guid.CreateVersion7(), traveller.Id, draft.Destination, draft.ProductCode, file.Code, name, mediaType, content.Length, sha, now);
            await documents.SetAsync(attachment, DocumentContent.TravellerAttachments, protector.Protect(base64), cancellationToken);
            attachment.DraftId = draft.Id;
            attachment.SentAt = now;
            await vault.Session.SaveAsync(attachment, cancellationToken);
            sent.Add(new AttachmentV1(file.Code, name, mediaType, content.Length, sha, base64));
        }

        return sent;
    }

    /// <summary>The file is of an accepted type by its content, and the country's malware check does not refuse it.</summary>
    private async Task<DocumentScanResult> CheckContentAsync(byte[] content, string mediaType, IReadOnlyList<string> acceptedMediaTypes, CancellationToken cancellationToken)
    {
        if (!acceptedMediaTypes.Contains(mediaType) || !Signatures.TryGetValue(mediaType, out var signatures) || !signatures.Any(sig => content.AsSpan().StartsWith(sig)))
        {
            throw ServiceProblemException.Invalid("mediaType", $"upload {string.Join(", ", acceptedMediaTypes.Select(Short))}");
        }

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

        return scan;
    }

    /// <summary>Unsent uploads by default; one application's documents with a draft id; every sent document with <paramref name="sent"/>.</summary>
    public async Task<IReadOnlyList<TravellerAttachmentView>> ListAsync(Guid accountId, Guid? draftId, CancellationToken cancellationToken, bool sent = false)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var query = vault.Session.Query<TravellerAttachment>().Where(a => a.TravellerId == traveller.Id && !a.RequirementCode.StartsWith("face:")); // ADR-076: photos are not documents the traveller uploaded
        query = draftId is { } id ? query.Where(a => a.DraftId == id) : sent ? query.Where(a => a.DraftId != null) : query.Where(a => a.DraftId == null);
        return (await query.OrderBy(a => a.Destination).ThenBy(a => a.ProductCode).ThenBy(a => a.RequirementCode).ToListAsync(cancellationToken)).Select(ToView).ToList();
    }

    /// <summary>One of the traveller's own documents, to look at it again without downloading it (Ahmad 23 December 2026).</summary>
    public async Task<(string FileName, string MediaType, byte[] Content)> OpenAsync(Guid accountId, Guid id, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var attachment = await vault.Session.GetAsync<TravellerAttachment>(id, cancellationToken);
        if (attachment is null || attachment.TravellerId != traveller.Id || FacePhotos.IsPhoto(attachment.RequirementCode) || !DocumentContent.Has(attachment))
        {
            throw ServiceProblemException.NotFound("attachment");
        }

        return (attachment.FileName, attachment.MediaType, Convert.FromBase64String(protector.Unprotect(await ContentOfAsync(attachment, cancellationToken))));
    }

    /// <summary>An unsent upload or a profile document can be removed; a sent copy stays with its application.</summary>
    public async Task DeleteAsync(Guid accountId, Guid id, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var attachment = await vault.Session.GetAsync<TravellerAttachment>(id, cancellationToken);
        if (attachment is null || attachment.TravellerId != traveller.Id || FacePhotos.IsPhoto(attachment.RequirementCode))
        {
            throw ServiceProblemException.NotFound("attachment");
        }

        if (attachment.DraftId is not null)
        {
            throw ServiceProblemException.Conflict("attachment-sent", "this document was sent with an application and stays with it");
        }

        await documents.RemoveAsync(attachment, cancellationToken);
        await vault.Session.DeleteAsync(attachment, cancellationToken);
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(accountId.ToString(), "attachment.deleted", AuditOutcomes.Succeeded, attachment.Destination == Shared ? null : attachment.Destination, TargetType: nameof(TravellerAttachment), TargetId: id.ToString()), cancellationToken);
    }

    /// <summary>
    /// The files an application carries (ADR-040): the traveller's unsent uploads for this destination's service,
    /// or, on renewal, copies of the files sent with the renewed application. Every required document must be there.
    /// Binds the files to the draft; the caller saves the draft first.
    /// ADR-063 (walkthrough item 12): a type the hosting country withholds from this destination is not sent, even when
    /// required (the draft records it, the officer sees it as withheld); financial documents are document types too,
    /// sent as files: the latest analysed one of each type the destination asks for, and, where the service takes
    /// financial evidence (<paramref name="financialFiles"/>), the latest of every type.
    /// </summary>
    public async Task<IReadOnlyList<AttachmentV1>?> TakeForAsync(Traveller traveller, string destination, string productCode, IReadOnlyList<AttachmentRequirement>? requirements, DestinationDraft draft, Guid? renewedDraftId, CancellationToken cancellationToken,
        IReadOnlySet<string>? withheld = null, bool financialFiles = false)
    {
        withheld ??= new HashSet<string>(StringComparer.Ordinal);
        var withheldAsked = (requirements ?? []).Select(r => r.Code).Where(withheld.Contains).Distinct(StringComparer.Ordinal).ToList();
        // A financial file the traveller has, which this destination would have received, is also reported as withheld.
        if (financialFiles)
        {
            foreach (var code in FinancialAttachmentCodes.All.Where(c => withheld.Contains(c) && !withheldAsked.Contains(c)))
            {
                var documentClass = FinancialAttachmentCodes.ClassFor(code);
                if (await vault.Session.Query<FinancialDocument>().AnyAsync(f => f.TravellerId == traveller.Id && f.Status == FinancialDocumentStatus.Analysed && f.DocumentClass == documentClass, cancellationToken))
                {
                    withheldAsked.Add(code);
                }
            }
        }

        draft.WithheldAttachments = withheldAsked.Count == 0 ? null : string.Join(',', withheldAsked);
        requirements = (requirements ?? []).Where(r => !withheld.Contains(r.Code)).ToList();
        var implicitFinancial = financialFiles
            ? FinancialAttachmentCodes.All.Where(c => !withheld.Contains(c) && !requirements.Any(r => r.Code == c)).ToList()
            : [];
        if (requirements.Count == 0 && implicitFinancial.Count == 0)
        {
            return null;
        }

        var session = vault.Session;
        var codes = requirements.Select(r => r.Code).ToList();
        var files = await session.Query<TravellerAttachment>()
            .Where(a => a.TravellerId == traveller.Id && a.Destination == destination && a.ProductCode == productCode && a.DraftId == null && codes.Contains(a.RequirementCode))
            .ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();

        // ADR-049 decision 3: a document uploaded once for several services is copied to each application that asks for it.
        var shared = await session.Query<TravellerAttachment>()
            .Where(a => a.TravellerId == traveller.Id && a.Destination == Shared && a.DraftId == null && codes.Contains(a.RequirementCode))
            .OrderByDescending(a => a.UploadedAt)
            .ToListAsync(cancellationToken);
        foreach (var file in shared.Where(f => !files.Any(x => x.RequirementCode == f.RequirementCode) && DocumentContent.Has(f)))
        {
            var requirement = requirements.First(r => r.Code == file.RequirementCode);
            if (!requirement.AcceptedMediaTypes.Contains(file.MediaType) || file.SizeBytes > requirement.MaxSizeKb * 1024)
            {
                throw ServiceProblemException.Invalid("attachments", $"{destination} needs '{requirement.Label.For(null)}' as {string.Join(", ", requirement.AcceptedMediaTypes.Select(Short))} of at most {requirement.MaxSizeKb} KB: upload it for {destination} separately");
            }

            var copy = TravellerAttachment.Create(Guid.CreateVersion7(), traveller.Id, destination, productCode, file.RequirementCode, file.FileName, file.MediaType, file.SizeBytes, file.Sha256, now);
            await documents.CopyAsync(file, copy, DocumentContent.TravellerAttachments, cancellationToken);
            copy.ScanVerdict = file.ScanVerdict;
            copy.ScanEngine = file.ScanEngine;
            await session.SaveAsync(copy, cancellationToken);
            files.Add(copy);
        }

        if (renewedDraftId is { } renewed)
        {
            var previous = await session.Query<TravellerAttachment>().Where(a => a.DraftId == renewed && codes.Contains(a.RequirementCode)).ToListAsync(cancellationToken);
            foreach (var old in previous.Where(p => !files.Any(f => f.RequirementCode == p.RequirementCode) && DocumentContent.Has(p)))
            {
                var copy = TravellerAttachment.Create(Guid.CreateVersion7(), traveller.Id, destination, productCode, old.RequirementCode, old.FileName, old.MediaType, old.SizeBytes, old.Sha256, now);
                await documents.CopyAsync(old, copy, DocumentContent.TravellerAttachments, cancellationToken);
                await session.SaveAsync(copy, cancellationToken);
                files.Add(copy);
            }
        }

        // ADR-063 (walkthrough item 12): financial document types come from the analysed financial documents.
        var fromFinancial = new HashSet<Guid>();
        foreach (var code in codes.Where(c => FinancialAttachmentCodes.All.Contains(c) && !files.Any(f => f.RequirementCode == c)).Concat(implicitFinancial))
        {
            var requirement = requirements.FirstOrDefault(r => r.Code == code);
            if (await FinancialCopyAsync(traveller, destination, productCode, code, requirement, now, cancellationToken) is { } copy)
            {
                files.Add(copy);
                fromFinancial.Add(copy.Id);
            }
        }

        var missing = requirements.Where(r => r.Required && !files.Any(f => f.RequirementCode == r.Code)).ToList();
        if (missing.Count > 0)
        {
            throw ServiceProblemException.Invalid("attachments", $"{destination} needs these documents for {productCode}: {string.Join(", ", missing.Select(m => m.Label.For(null)))}");
        }

        if (files.Where(f => !fromFinancial.Contains(f.Id)).Sum(f => (long)f.SizeBytes) > MaxBytesPerApplication)
        {
            throw ServiceProblemException.Invalid("attachments", $"the documents for {destination} add up to more than {MaxBytesPerApplication / (1024 * 1024)} MB");
        }

        var sent = new List<AttachmentV1>();
        foreach (var file in files.OrderBy(f => f.RequirementCode, StringComparer.Ordinal))
        {
            // ADR-051 decision 6: a document uploaded for one service also becomes a profile document of its type,
            // reused by later applications, amendments and renewals, unless the profile already holds one.
            if (DocumentContent.Has(file) && !fromFinancial.Contains(file.Id) && !shared.Any(f => f.RequirementCode == file.RequirementCode))
            {
                var kept = TravellerAttachment.Create(Guid.CreateVersion7(), traveller.Id, Shared, Shared, file.RequirementCode, file.FileName, file.MediaType, file.SizeBytes, file.Sha256, now);
                await documents.CopyAsync(file, kept, DocumentContent.TravellerAttachments, cancellationToken);
                kept.ScanVerdict = file.ScanVerdict;
                kept.ScanEngine = file.ScanEngine;
                await session.SaveAsync(kept, cancellationToken);
                shared.Add(kept);
            }

            file.DraftId = draft.Id;
            file.SentAt = now;
            sent.Add(new AttachmentV1(file.RequirementCode, file.FileName, file.MediaType, file.SizeBytes, file.Sha256, protector.Unprotect(await ContentOfAsync(file, cancellationToken))));
        }

        return sent.Count == 0 ? null : sent;
    }

    /// <summary>
    /// ADR-063 (walkthrough item 12): a copy, for this application, of the latest analysed financial document of the
    /// type <paramref name="code"/>; null when there is none with a file (an open-banking read has no file) or it does
    /// not fit the requirement.
    /// </summary>
    private async Task<TravellerAttachment?> FinancialCopyAsync(Traveller traveller, string destination, string productCode, string code, AttachmentRequirement? requirement, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var documentClass = FinancialAttachmentCodes.ClassFor(code);
        var latest = (await vault.Session.Query<FinancialDocument>()
            .Where(f => f.TravellerId == traveller.Id && f.Status == FinancialDocumentStatus.Analysed && f.DocumentClass == documentClass)
            .OrderByDescending(f => f.AnalysedAt)
            .ToListAsync(cancellationToken))
            .FirstOrDefault(DocumentContent.Has);
        if (latest is null
            || !(requirement?.AcceptedMediaTypes ?? FinancialAttachmentCodes.MediaTypes).Contains(latest.MediaType)
            || latest.SizeBytes > (requirement is null ? FinancialAttachmentCodes.MaxBytes : requirement.MaxSizeKb * 1024L))
        {
            return null;
        }

        var copy = TravellerAttachment.Create(Guid.CreateVersion7(), traveller.Id, destination, productCode, code, latest.FileName, latest.MediaType, (int)latest.SizeBytes, Convert.ToHexStringLower(Convert.FromHexString(latest.ContentHash)), now);
        await documents.CopyAsync(latest, copy, DocumentContent.TravellerAttachments, cancellationToken);
        await vault.Session.SaveAsync(copy, cancellationToken);
        return copy;
    }

    /// <summary>The files bound to an application, with their content, for its package (ADR-049: also when it is sent after a first approval).</summary>
    public async Task<IReadOnlyList<AttachmentV1>?> SentWithAsync(Guid draftId, CancellationToken cancellationToken)
    {
        var files = await vault.Session.Query<TravellerAttachment>().Where(a => a.DraftId == draftId && (a.ContentProtected != null || a.ContentKey != null)).ToListAsync(cancellationToken);
        if (files.Count == 0)
        {
            return null;
        }

        var sent = new List<AttachmentV1>();
        foreach (var f in files.OrderBy(f => f.RequirementCode, StringComparer.Ordinal))
        {
            sent.Add(new AttachmentV1(f.RequirementCode, f.FileName, f.MediaType, f.SizeBytes, f.Sha256, protector.Unprotect(await ContentOfAsync(f, cancellationToken))));
        }

        return sent;
    }

    /// <summary>
    /// Removes uploads for one service that were never sent within <see cref="UnsentLifetime"/>. Run by the home jobs
    /// worker. Profile documents (ADR-051 decision 6, the shared uploads) stay until the traveller deletes them.
    /// </summary>
    public async Task<int> PurgeUnsentAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow() - UnsentLifetime;
        var stale = await vault.Session.Query<TravellerAttachment>().Where(a => a.DraftId == null && a.Destination != Shared && a.UploadedAt < cutoff).ToListAsync(cancellationToken);
        foreach (var attachment in stale)
        {
            await documents.RemoveAsync(attachment, cancellationToken);
            await vault.Session.DeleteAsync(attachment, cancellationToken);
        }

        return stale.Count;
    }

    private async Task<string> ContentOfAsync(TravellerAttachment file, CancellationToken cancellationToken) =>
        await documents.GetAsync(file, cancellationToken)
        ?? throw ServiceProblemException.Conflict("attachment-missing", $"the stored copy of '{file.FileName}' cannot be read; upload it again");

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
