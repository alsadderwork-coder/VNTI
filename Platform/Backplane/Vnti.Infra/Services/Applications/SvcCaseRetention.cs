using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;
using Vnti.Infra.Storage;

namespace Vnti.Infra.Services.Applications;

/// <summary>
/// Retention periods of one destination (FR-AUD-004), set in that node's configuration because each
/// country applies its own law. Periods count from the end of the record's purpose: a decided case
/// from its decision, or from the end of its authorisation's validity when it was granted.
/// </summary>
public sealed class CaseRetentionOptions
{
    /// <summary>Days to keep case content (submission package, applicant name, answers to information requests); null (the default, ADR-089): always.</summary>
    public int? CaseContentDays { get; set; }

    /// <summary>Days to keep movement events, bookings and carrier events; null (the default, ADR-089): always.</summary>
    public int? MovementDays { get; set; }
}

public sealed record RetentionPolicyView(string Jurisdiction, IReadOnlyList<RetentionCategoryView> Categories, int CasesOnLegalHold, int CasesRedacted);

public sealed record RetentionCategoryView(string Category, int? Days, string StartsFrom, string Then);

/// <summary>
/// Applies the destination's retention policy. Case content is redacted in place: the decision,
/// findings, status history and audit chain stay, so the decision remains explainable. A case on
/// legal hold is skipped until a supervisor lifts the hold. Signed screening hits are kept as they
/// are, because changing them would break their signature; they hold list match attributes only.
/// </summary>
public sealed class SvcCaseRetention(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, NodeSettings node, CaseRetentionOptions options, TimeProvider timeProvider, DocumentContent documents)
{
    public const string Actor = "retention";
    private const int Batch = 50;

    private static readonly ApplicationStatus[] Closed = [ApplicationStatus.Granted, ApplicationStatus.Refused, ApplicationStatus.Withdrawn];

    public async Task<RetentionPolicyView> PolicyAsync(CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        return new RetentionPolicyView(
            node.CountryValue,
            [
                new("case-content", options.CaseContentDays, "decision, or end of the authorisation's validity when granted", "package, applicant name and information-request answers redacted; decision, findings and history kept"),
                new("movement", options.MovementDays, "event time", "border, carrier and booking records deleted unless an open discrepancy needs them"),
            ],
            await session.Query<DestinationApplication>().CountAsync(a => a.LegalHold, cancellationToken),
            await session.Query<DestinationApplication>().CountAsync(a => a.ContentRedactedAt != null, cancellationToken));
    }

    public async Task<IReadOnlyList<Guid>> DueRedactionsAsync(CancellationToken cancellationToken)
    {
        if (options.CaseContentDays is not { } days)
        {
            return [];
        }

        var cutoff = timeProvider.GetUtcNow().AddDays(-days);
        var session = unitOfWork.Session;
        var candidates = await session.Query<DestinationApplication>()
            .Where(a => a.ContentRedactedAt == null && !a.LegalHold && a.DecidedAt != null && a.DecidedAt < cutoff && Closed.Contains(a.Status))
            .OrderBy(a => a.DecidedAt).Select(a => a.Id).Take(Batch * 2).ToListAsync(cancellationToken);

        // A granted case is kept while its authorisation is valid, and for the period after it ends.
        var stillValid = await session.Query<Authorisation>()
            .Where(z => candidates.Contains(z.ApplicationId) && z.ValidUntil >= cutoff)
            .Select(z => z.ApplicationId).ToListAsync(cancellationToken);
        return candidates.Except(stillValid).Take(Batch).ToList();
    }

    public async Task RedactAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(applicationId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (application is null || application.ContentRedactedAt is not null || application.LegalHold)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        application.PackageProtected = caseStatus.Protector.Protect("{}");
        application.PreviousEmployersProtected = null;
        application.ApplicantNameProtected = caseStatus.Protector.Protect("(removed under the retention policy)");
        application.DocumentNumberLookup = $"redacted:{application.Id:N}";
        application.NameLookup = null;
        application.SurnameLookup = null;
        application.PersonLookup = null;
        application.ContentRedactedAt = now;
        foreach (var request in await session.Query<InformationRequest>().Where(r => r.ApplicationId == applicationId && r.Response != null).ToListAsync(cancellationToken))
        {
            request.Response = "(removed under the retention policy)";
        }

        // ADR-040: the documents go with the rest of the content; the list of what was received stays.
        foreach (var attachment in await session.Query<CaseAttachment>().Where(a => a.ApplicationId == applicationId && (a.ContentProtected != null || a.ContentKey != null)).ToListAsync(cancellationToken))
        {
            await documents.RemoveAsync(attachment, cancellationToken);
            attachment.PictureProtected = null;
        }

        await audit.AppendAsync(session, new AuditEntry(Actor, "retention.case-content-redacted", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(DestinationApplication), TargetId: applicationId.ToString(), Reason: $"case-content after {options.CaseContentDays} days"), cancellationToken);
    }

    /// <summary>Authorisations with movement data past the period; Guid.Empty stands for records linked to no authorisation.</summary>
    public async Task<IReadOnlyList<Guid>> DueMovementPurgesAsync(CancellationToken cancellationToken)
    {
        if (options.MovementDays is not { } days)
        {
            return [];
        }

        var cutoff = timeProvider.GetUtcNow().AddDays(-days);
        var ids = await unitOfWork.Session.Query<MovementEvent>()
            .Where(e => e.EventTime < cutoff)
            .Select(e => e.AuthorisationId ?? Guid.Empty).Distinct().Take(Batch).ToListAsync(cancellationToken);
        return ids;
    }

    public async Task PurgeMovementAsync(Guid authorisationId, CancellationToken cancellationToken)
    {
        if (options.MovementDays is not { } days)
        {
            return;
        }

        var session = unitOfWork.Session;
        var cutoff = timeProvider.GetUtcNow().AddDays(-days);
        Guid? linked = authorisationId == Guid.Empty ? null : authorisationId;
        var events = await session.Query<MovementEvent>().Where(e => e.AuthorisationId == linked && e.EventTime < cutoff).ToListAsync(cancellationToken);
        var airline = await session.Query<AirlineEvent>().Where(e => e.AuthorisationId == linked && e.EventTime < cutoff).ToListAsync(cancellationToken);
        var cutoffDate = DateOnly.FromDateTime(cutoff.UtcDateTime);
        var bookings = await session.Query<PassengerBooking>().Where(b => b.AuthorisationId == linked && b.ExpectedArrival < cutoffDate).ToListAsync(cancellationToken);
        foreach (var row in events.Cast<object>().Concat(airline).Concat(bookings))
        {
            await session.DeleteAsync(row, cancellationToken);
        }

        await audit.AppendAsync(session, new AuditEntry(Actor, "retention.movement-purged", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(Authorisation), TargetId: linked?.ToString(), Reason: $"{events.Count} border, {airline.Count} carrier, {bookings.Count} booking records after {days} days"), cancellationToken);
    }

    public async Task SetLegalHoldAsync(Guid applicationId, bool hold, string reason, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
        {
            throw ServiceProblemException.Invalid("reason", "record the legal basis, at most 500 characters");
        }

        var application = await unitOfWork.Session.GetAsync<DestinationApplication>(applicationId, cancellationToken) ?? throw ServiceProblemException.NotFound("application");
        if (hold && application.ContentRedactedAt is not null)
        {
            throw ServiceProblemException.Conflict("already-redacted", "the case content was already removed under the retention policy");
        }

        application.LegalHold = hold;
        application.LegalHoldReason = hold ? reason.Trim() : null;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, hold ? "retention.legal-hold-placed" : "retention.legal-hold-lifted", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(DestinationApplication), TargetId: applicationId.ToString(), Reason: reason.Trim()), cancellationToken);
    }
}
