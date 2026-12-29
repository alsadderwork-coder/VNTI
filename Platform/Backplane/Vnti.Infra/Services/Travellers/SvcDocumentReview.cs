using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Identity;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Travellers;

/// <summary>The picture of the photo page of a passport without a chip.</summary>
public sealed record PassportPageInput(string MediaType, string ContentBase64);

/// <param name="Decision">accept, newPicture or refuse.</param>
/// <param name="Note">Sent to the traveller. Required for newPicture and refuse.</param>
public sealed record DocumentReviewDecision(string Decision, string? Note);

/// <summary>One automatic check of the identity check, by its latest result.</summary>
public sealed record DocumentCheckView(EvidenceKind Kind, EvidenceOutcome Outcome, IReadOnlyList<string>? Mismatches);

/// <summary>What an officer compares: the typed details and passport, the page picture and the photos of the live check.</summary>
public sealed record DocumentReviewView(
    Guid Id,
    Guid TravellerId,
    Guid DocumentId,
    DocumentReviewStatus Status,
    DateTimeOffset CreatedAt,
    PersonalDetails? Personal,
    DocumentView? Document,
    IReadOnlyList<DocumentCheckView> Checks,
    IReadOnlyList<FacePhotoView> Photos,
    string? ReviewedBy,
    string? Note,
    DateTimeOffset? ResolvedAt);

/// <summary>
/// ADR-079 (Ahmad, 25 December 2026): a passport without a chip. The traveller adds a picture of its photo page and passes
/// the same live face check; then an officer of the country that holds the profile compares the picture with the details.
/// Nothing here says the passport was proved genuine by a machine: the evidence names the officer's check, and a
/// destination still sees that no chip was read. The page picture never leaves this country.
/// </summary>
public sealed class SvcDocumentReview(UnitOfWork vault, SvcAudit vaultAudit, SvcProfile profiles, SvcFacePhotos photos, SvcAttachments attachments, HomeSettings home, TimeProvider timeProvider)
{
    private const string Purpose = "document-review";
    private const int MaxNote = 1000;

    /// <summary>The method destinations read next to the evidence.</summary>
    public const string OfficerMethod = "no chip: an officer compared a picture of the passport page with the details and the live photo";

    /// <summary>ADR-083: the same check for a passport that has a chip which the traveller's phone could not read.</summary>
    public const string UnreadChipMethod = "chip not read: an officer compared a picture of the passport page with the details and the live photo";

    /// <summary>The evidence of an officer's check. It stands where the chip's signature would.</summary>
    public static EvidenceRecord OfficerCheck(TravelDocument document, string country, string? vettingBasis, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(document);
        var record = EvidenceRecord.Create(Guid.CreateVersion7(), document.TravellerId, document.Id, EvidenceKind.DocumentAuthenticity, EvidenceOutcome.Passed, null, VntiEvidence.HomeProvider, document.ChipUnreadable ? "officer:chip-not-read" : "officer:no-chip", now, now.AddDays(365));
        record.Method = document.ChipUnreadable ? UnreadChipMethod : OfficerMethod;
        record.ProcessingLocation = VntiEvidence.HomeProvider;
        record.VettingCountry = country;
        record.VettingBasis = vettingBasis ?? VettingBases.Home;
        return record;
    }

    public async Task AddPageAsync(Guid accountId, Guid documentId, PassportPageInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        byte[] content;
        try
        {
            content = Convert.FromBase64String(input.ContentBase64 ?? string.Empty);
        }
        catch (FormatException)
        {
            throw ServiceProblemException.Invalid("content", "base64 content expected");
        }

        if (content.Length is 0 or > FacePhotos.MaxPageBytes)
        {
            throw ServiceProblemException.Invalid("content", $"the picture must be at most {FacePhotos.MaxPageBytes / 1024 / 1024} MB");
        }

        await attachments.CheckContentAsync(content, (input.MediaType ?? string.Empty).Trim().ToLowerInvariant(), ["image/jpeg", "image/png"], cancellationToken);
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var session = vault.Session;
        await session.LockAsync(traveller, LockMode.Upgrade, cancellationToken);
        await session.RefreshAsync(traveller, cancellationToken);
        var document = await session.Query<TravelDocument>().SingleOrDefaultAsync(d => d.Id == documentId && d.TravellerId == traveller.Id && d.Status == DocumentStatus.Active, cancellationToken)
            ?? throw ServiceProblemException.NotFound("document");
        if (!document.WithoutChip)
        {
            throw ServiceProblemException.Conflict("has-chip", "a picture of the page is only needed for a passport without a chip");
        }

        // The picture an officer looks at, or accepted, is not exchanged.
        var open = traveller.Status is ProfileStatus.Incomplete or ProfileStatus.IdentityPending or ProfileStatus.CorrectionRequired
            || (traveller.Status == ProfileStatus.Active && !await profiles.DocumentVerifiedAsync(document.Id, cancellationToken));
        if (!open)
        {
            throw ServiceProblemException.Conflict("on-hold", "this picture was already sent for a check");
        }

        // ADR-083: without a face there is nothing to compare the selfie with. Where no face service answers, the officer sees it.
        if (await profiles.PageFaceAsync(content, cancellationToken) is { Unavailable: false, Face: null })
        {
            throw ServiceProblemException.Invalid("no-face", "no face was found on this picture: take a new one that shows the whole photo page, sharp and without reflections");
        }

        await photos.KeepPageAsync(traveller.Id, document.Id, content, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "profile.passport-page-added", AuditOutcomes.Succeeded, TargetType: nameof(TravelDocument), TargetId: document.Id.ToString()), cancellationToken);
    }

    public async Task<IReadOnlyList<DocumentReviewView>> ListAsync(bool openOnly, string actor, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var query = session.Query<DocumentReview>().Where(r => r.Status != DocumentReviewStatus.Superseded);
        // The oldest open case first; with decided ones, the newest first.
        var rows = await (openOnly ? query.Where(r => r.Status == DocumentReviewStatus.Open).OrderBy(r => r.CreatedAt) : query.OrderByDescending(r => r.CreatedAt)).Take(200).ToListAsync(cancellationToken);
        var travellerIds = rows.Select(r => r.TravellerId).Distinct().ToList();
        var documentIds = rows.Select(r => r.DocumentId).Distinct().ToList();
        var travellers = (await session.Query<Traveller>().Where(t => travellerIds.Contains(t.Id)).ToListAsync(cancellationToken)).ToDictionary(t => t.Id);
        var documents = (await session.Query<TravelDocument>().Where(d => documentIds.Contains(d.Id)).ToListAsync(cancellationToken)).ToDictionary(d => d.Id);
        var evidence = (await session.Query<EvidenceRecord>().Where(e => e.DocumentId != null && documentIds.Contains(e.DocumentId.Value)).ToListAsync(cancellationToken)).ToLookup(e => e.DocumentId!.Value);
        var faces = await photos.ListAsync(travellerIds, cancellationToken);
        var pages = await photos.PagesAsync(travellerIds, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(actor, "document-review.listed", AuditOutcomes.Succeeded, Reason: $"cases {rows.Count}", Purpose: Purpose), cancellationToken);
        return rows.Select(r => new DocumentReviewView(
            r.Id,
            r.TravellerId,
            r.DocumentId,
            r.Status,
            r.CreatedAt,
            profiles.ReadPersonal(travellers[r.TravellerId]),
            documents.TryGetValue(r.DocumentId, out var document) ? profiles.ToView(document) with { Number = profiles.DecryptNumber(document), HasPagePicture = pages.Contains(document.Id) } : null,
            evidence[r.DocumentId].GroupBy(e => e.Kind).Select(g => g.MaxBy(e => e.ObservedAt)!).OrderBy(e => e.Kind)
                .Select(e => new DocumentCheckView(e.Kind, e.Outcome, SvcProfile.MismatchesOf(e))).ToList(),
            faces[r.TravellerId].ToList(),
            r.ReviewedBy,
            r.Note,
            r.ResolvedAt)).ToList();
    }

    /// <summary>The page picture for an officer of this country; the opening is audited.</summary>
    public async Task<(string MediaType, byte[] Content)> OpenPageAsync(Guid documentId, string actor, CancellationToken cancellationToken)
    {
        var document = await vault.Session.GetAsync<TravelDocument>(documentId, cancellationToken) ?? throw ServiceProblemException.NotFound("document");
        return await photos.OpenAsync(document.TravellerId, FacePhotos.Page(document.Id), actor, Purpose, cancellationToken);
    }

    public async Task DecideAsync(Guid reviewId, DocumentReviewDecision input, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var status = input.Decision switch
        {
            "accept" => DocumentReviewStatus.Accepted,
            "newPicture" => DocumentReviewStatus.PictureRequested,
            "refuse" => DocumentReviewStatus.Refused,
            _ => throw ServiceProblemException.Invalid("decision", "the decision is accept, newPicture or refuse"),
        };
        var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        if (note is null ? status != DocumentReviewStatus.Accepted : note.Length > MaxNote)
        {
            throw ServiceProblemException.Invalid("note", $"write to the traveller what is wrong, in up to {MaxNote} characters");
        }

        var session = vault.Session;
        var review = await session.GetAsync<DocumentReview>(reviewId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("review");
        if (review.Status != DocumentReviewStatus.Open)
        {
            throw ServiceProblemException.Conflict("decided", "this check is already decided");
        }

        var traveller = await session.GetAsync<Traveller>(review.TravellerId, LockMode.Upgrade, cancellationToken);
        if (traveller.Status != ProfileStatus.DocumentReview)
        {
            // A duplicate review comes first, and a suspended profile is not released from here.
            throw ServiceProblemException.Conflict("on-hold", $"the profile is {traveller.Status}: that has to be resolved first");
        }

        var document = await session.GetAsync<TravelDocument>(review.DocumentId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        review.Status = status;
        review.ReviewedBy = actor;
        review.Note = note;
        review.ResolvedAt = now;
        traveller.Status = status == DocumentReviewStatus.Accepted ? ProfileStatus.Active : ProfileStatus.CorrectionRequired;
        traveller.UpdatedAt = now;
        if (status == DocumentReviewStatus.Accepted)
        {
            await session.SaveAsync(OfficerCheck(document, home.Country, traveller.VettingBasis, now), cancellationToken);
        }
        else
        {
            // The picture was not usable: it is not kept, and the traveller's application goes back to the passport step.
            if (status == DocumentReviewStatus.Refused)
            {
                document.Status = DocumentStatus.Cancelled;
            }

            await photos.RemovePageAsync(traveller.Id, document.Id, cancellationToken);
        }

        var (subject, body) = TravellerNotices.PassportCheck(traveller.PreferredLanguage ?? "en", status, note);
        await session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.NotifyTraveller, MessagePurposes.TravellerNotification, review.Id.ToString(), new NotifyTravellerV1(traveller.AccountId, subject, body), now, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(actor, "document-review.decided", AuditOutcomes.Succeeded, TargetType: nameof(DocumentReview), TargetId: review.Id.ToString(), Reason: note is null ? status.ToString() : $"{status}: {note}", Purpose: Purpose), cancellationToken);
    }
}
