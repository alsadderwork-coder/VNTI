using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.EventHandlers;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Movement;

public enum BorderSyncState
{
    Pending,
    Synced,
    Failing,
}

/// <summary>
/// Writes authorisations back to the destination's national border system (FR-INT-002). Every change
/// (issue, status change, re-link, stay extension) raises the revision and is attempted at once
/// through a local message; a failed attempt is kept with its error and retried by the job pass with
/// exponential backoff. The case view shows the state (FR-INT-007), so a failure is never silent.
/// </summary>
public sealed class SvcBorderWriteBack(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, IBorderSystemProvider border, SvcNationalAuthorisation national, TimeProvider timeProvider)
{
    public const string Actor = "border-writeback";
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromHours(6);
    private const int Batch = 50;

    public static BorderSyncState StateOf(Authorisation authorisation) =>
        authorisation.BorderSyncedRevision == authorisation.BorderRevision ? BorderSyncState.Synced
        : authorisation.BorderSyncAttempts > 0 ? BorderSyncState.Failing
        : BorderSyncState.Pending;

    /// <summary>
    /// Called inside the transaction that changed the authorisation. A linked authorisation's national
    /// ETA or eVisa record receives the same changes (ADR-033 R2).
    /// </summary>
    public async Task MarkChangedAsync(Authorisation authorisation, string correlationId, CancellationToken cancellationToken)
    {
        await national.MarkChangedAsync(authorisation, correlationId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        authorisation.BorderRevision++;
        authorisation.BorderSyncDueAt = now;
        authorisation.BorderSyncAttempts = 0;
        authorisation.BorderSyncError = null;
        await unitOfWork.Session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.BorderWriteBack, MessagePurposes.ApplicationProcessing, correlationId, new BorderWriteBackV1(authorisation.Id), now, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> DueAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return await unitOfWork.Session.Query<Authorisation>()
            .Where(a => a.BorderSyncDueAt != null && a.BorderSyncDueAt <= now)
            .OrderBy(a => a.BorderSyncDueAt).Select(a => a.Id).Take(Batch).ToListAsync(cancellationToken);
    }

    public async Task SyncAsync(Guid authorisationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var authorisation = await session.GetAsync<Authorisation>(authorisationId, LockMode.Upgrade, cancellationToken);
        if (authorisation is null || authorisation.BorderSyncDueAt is null || authorisation.BorderSyncedRevision == authorisation.BorderRevision)
        {
            return;
        }

        var application = await session.GetAsync<DestinationApplication>(authorisation.ApplicationId, cancellationToken);
        var product = await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
        // After retention removed the case content, the authorisation's own fields still carry the binding.
        var package = application.ContentRedactedAt is null ? caseStatus.ReadPackage(application) : null;
        var documentNumber = authorisation.DocumentNumberProtected is { } protectedNumber ? caseStatus.Protector.Unprotect(protectedNumber) : package?.Document.Number;
        if (documentNumber is null)
        {
            authorisation.BorderSyncDueAt = null;
            authorisation.BorderSyncError = "no document number left to send";
            return;
        }

        var record = new BorderAuthorisationRecord(
            authorisation.AuthorisationNumber,
            authorisation.BorderRevision,
            authorisation.Status.ToString(),
            authorisation.ProductCode,
            authorisation.ValidFrom,
            authorisation.ValidUntil,
            ProductDefinition.Parse(product.DefinitionJson).MaxStayDays + authorisation.StayExtensionDays,
            package?.Document.DocumentType ?? Core.Services.Identity.DocumentTypes.Passport,
            authorisation.DocumentIssuingCountry,
            documentNumber,
            application.Nationality,
            authorisation.FastTrack);

        var now = timeProvider.GetUtcNow();
        try
        {
            authorisation.BorderReference = await border.PublishAsync(record, cancellationToken);
            authorisation.BorderSyncedRevision = record.Revision;
            authorisation.BorderSyncedAt = now;
            authorisation.BorderSyncDueAt = null;
            authorisation.BorderSyncAttempts = 0;
            authorisation.BorderSyncError = null;
            await audit.AppendAsync(session, new AuditEntry(Actor, "border.written-back", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"revision {record.Revision} {record.Status}"), cancellationToken);
        }
        catch (ProviderUnavailableException)
        {
            authorisation.BorderSyncAttempts++;
            authorisation.BorderSyncError = "border system unavailable";
            var backoff = TimeSpan.FromMinutes(Math.Pow(2, Math.Min(authorisation.BorderSyncAttempts - 1, 10)));
            authorisation.BorderSyncDueAt = now + (backoff < MaxBackoff ? backoff : MaxBackoff);
            await audit.AppendAsync(session, new AuditEntry(Actor, "border.write-back-failed", AuditOutcomes.Failed, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"revision {record.Revision}, attempt {authorisation.BorderSyncAttempts}"), cancellationToken);
        }
    }
}
