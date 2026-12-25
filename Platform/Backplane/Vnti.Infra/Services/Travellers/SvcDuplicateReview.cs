using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Infra.Integration;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Travellers;

public sealed record DuplicateCaseView(Guid Id, decimal Score, ReviewStatus Status, DateTimeOffset CreatedAt, DuplicateParty Traveller, DuplicateParty Candidate, string? ProposedBy, string? ProposedReason, string? ResolvedBy, string? Reason);

public sealed record DuplicateParty(Guid TravellerId, ProfileStatus Status, string? Name, DateOnly? DateOfBirth, string? Nationality, IReadOnlyList<FacePhotoView>? Photos = null);

/// <summary>
/// Platform reviewer work on face deduplication candidates (ADR-022). The reviewer sees the
/// biographic data of both profiles and, since ADR-076, the passport photo and selfie of each. Resolution is
/// manual: distinct profiles are released, a confirmed duplicate is suspended. Confirming a
/// duplicate takes two reviewers (dual control for identity merge, FR-AUD-010): the first proposes,
/// a different reviewer confirms. Either can clear the pair as distinct.
/// </summary>
public sealed class SvcDuplicateReview(UnitOfWork vault, SvcAudit vaultAudit, SvcProfile profiles, SvcFacePhotos photos, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<DuplicateCaseView>> ListAsync(bool openOnly, string actor, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var query = session.Query<DuplicateReview>();
        if (openOnly)
        {
            query = query.Where(r => r.Status == ReviewStatus.Open || r.Status == ReviewStatus.PendingConfirmation);
        }

        var reviews = await query.OrderBy(r => r.CreatedAt).Take(100).ToListAsync(cancellationToken);
        var ids = reviews.SelectMany(r => new[] { r.TravellerId, r.CandidateTravellerId }).Distinct().ToList();
        var travellers = (await session.Query<Traveller>().Where(t => ids.Contains(t.Id)).ToListAsync(cancellationToken)).ToDictionary(t => t.Id);
        var faces = await photos.ListAsync(ids, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(actor, "dedup.reviews-listed", AuditOutcomes.Succeeded, Purpose: "duplicate-review"), cancellationToken);
        return reviews.Select(r => new DuplicateCaseView(r.Id, r.Score, r.Status, r.CreatedAt, Party(travellers, faces, r.TravellerId), Party(travellers, faces, r.CandidateTravellerId), r.ProposedBy, r.ProposedReason, r.ResolvedBy, r.Reason)).ToList();
    }

    public async Task ResolveAsync(Guid reviewId, bool duplicate, string reason, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw ServiceProblemException.Invalid("reason-required", "a reason is required");
        }

        var session = vault.Session;
        var review = await session.GetAsync<DuplicateReview>(reviewId, cancellationToken) ?? throw ServiceProblemException.NotFound("review");
        if (review.Status is not (ReviewStatus.Open or ReviewStatus.PendingConfirmation))
        {
            throw ServiceProblemException.Conflict("resolved", "this review is already resolved");
        }

        var now = timeProvider.GetUtcNow();
        if (duplicate && review.Status == ReviewStatus.Open)
        {
            review.Status = ReviewStatus.PendingConfirmation;
            review.ProposedBy = actor;
            review.ProposedReason = reason;
            review.ProposedAt = now;
            await vaultAudit.AppendAsync(session, new AuditEntry(actor, "dedup.duplicate-proposed", AuditOutcomes.Succeeded, TargetType: nameof(DuplicateReview), TargetId: review.Id.ToString(), Reason: reason, Purpose: "duplicate-review"), cancellationToken);
            return;
        }

        if (duplicate && string.Equals(review.ProposedBy, actor, StringComparison.Ordinal))
        {
            await vaultAudit.AppendAsync(session, new AuditEntry(actor, "dedup.duplicate-confirmed", AuditOutcomes.Denied, TargetType: nameof(DuplicateReview), TargetId: review.Id.ToString(), Reason: "confirmer is the proposer", Purpose: "duplicate-review"), cancellationToken);
            throw ServiceProblemException.Forbidden("dual-control", "a second reviewer must confirm the duplicate");
        }

        review.Status = duplicate ? ReviewStatus.ConfirmedDuplicate : ReviewStatus.ClearedDistinct;
        review.ResolvedBy = actor;
        review.Reason = reason;
        review.ResolvedAt = now;

        var traveller = await session.GetAsync<Traveller>(review.TravellerId, cancellationToken);
        if (duplicate)
        {
            traveller.Status = ProfileStatus.Suspended;
        }
        else if (!await session.Query<DuplicateReview>().AnyAsync(r => r.TravellerId == traveller.Id && r.Status == ReviewStatus.Open && r.Id != review.Id, cancellationToken))
        {
            // Released: the earlier verification evidence decides between Active and CorrectionRequired. ADR-079: a passport
            // without a chip that passed the other checks still waits for its own review.
            var latest = await session.Query<EvidenceRecord>().Where(e => e.TravellerId == traveller.Id && e.Kind != EvidenceKind.Deduplication).OrderByDescending(e => e.ObservedAt).Take(4).ToListAsync(cancellationToken);
            var documentWaits = await session.Query<DocumentReview>().AnyAsync(r => r.TravellerId == traveller.Id && r.Status == DocumentReviewStatus.Open, cancellationToken);
            traveller.Status = documentWaits ? ProfileStatus.DocumentReview : latest.Count > 0 && latest.All(e => e.Outcome == EvidenceOutcome.Passed) ? ProfileStatus.Active : ProfileStatus.CorrectionRequired;
        }

        traveller.UpdatedAt = now;
        await vaultAudit.AppendAsync(session, new AuditEntry(actor, "dedup.resolved", AuditOutcomes.Succeeded, TargetType: nameof(DuplicateReview), TargetId: review.Id.ToString(), Reason: $"{review.Status}: {reason}", Purpose: "duplicate-review"), cancellationToken);
    }

    private DuplicateParty Party(Dictionary<Guid, Traveller> travellers, ILookup<Guid, FacePhotoView> faces, Guid id)
    {
        if (!travellers.TryGetValue(id, out var traveller))
        {
            return new DuplicateParty(id, ProfileStatus.Incomplete, null, null, null);
        }

        var personal = profiles.ReadPersonal(traveller);
        return new DuplicateParty(id, traveller.Status, personal is null ? null : $"{personal.GivenNames} {personal.Surname}", personal?.DateOfBirth, personal?.Nationality, faces[id].ToList());
    }
}
