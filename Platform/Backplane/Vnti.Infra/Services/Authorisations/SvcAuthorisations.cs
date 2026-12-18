using Vnti.Core.Services.Identity;
using System.Security.Cryptography;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Authorisations;

public sealed record AuthorisationView(
    Guid Id,
    string AuthorisationNumber,
    Guid ApplicationId,
    string ApplicationNumber,
    string ProductCode,
    AuthorisationStatus Status,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    DateTimeOffset IssuedAt,
    BorderSyncView? Border = null,
    bool FastTrack = false,
    string DocumentType = "P",
    bool VisaEffect = true,
    NationalSyncView? National = null,
    bool PartiallyVerified = false);

/// <summary>Where the national border system stands on this authorisation (FR-INT-002, FR-INT-007).</summary>
public sealed record BorderSyncView(BorderSyncState State, int Revision, int? SyncedRevision, DateTimeOffset? SyncedAt, int Attempts, DateTimeOffset? NextAttemptAt, string? Error)
{
    public static BorderSyncView Of(Authorisation a) =>
        new(SvcBorderWriteBack.StateOf(a), a.BorderRevision, a.BorderSyncedRevision, a.BorderSyncedAt, a.BorderSyncAttempts, a.BorderSyncDueAt, a.BorderSyncError);
}

/// <summary>
/// Granted authorisations (FR-CRE): issue with a signed credential bound to one travel document,
/// revoke and suspend, and re-link to a new document after the traveller replaced it (SRS v1.2).
/// </summary>
public sealed class SvcAuthorisations(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, CredentialSigner signer, SvcWalletIssuance wallet, SvcBorderWriteBack border, NodeSettings node, Settings.CountrySettingsCache settings, TimeProvider timeProvider)
{
    private const string NumberAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>
    /// Grants the application. A home approval (ADR-049) issues no authorisation: the home country approves its citizen's
    /// submission, which then goes to the destinations; returns null for it.
    /// </summary>
    public async Task<Authorisation?> GrantAsync(DestinationApplication application, ProductDefinition definition, SubmissionPackageV1 package, string actor, string reason, CancellationToken cancellationToken, LocalText? reasonLabel = null, string? travellerNote = null)
    {
        var now = timeProvider.GetUtcNow();
        if (definition.Kind == ProductKinds.HomeApproval)
        {
            await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "home-approval.approved", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), TargetId: application.Id.ToString(), CorrelationId: application.HomeDraftId.ToString()), cancellationToken);
            await caseStatus.MoveAsync(application, ApplicationStatus.Granted, actor, reason, cancellationToken, new StatusExtras(NextAction: "Approved by your home country; sent to the destinations", ReasonCode: reasonLabel is null ? null : reason, ReasonLabel: reasonLabel, TravellerNote: travellerNote));
            return null;
        }

        var documentEnd = new DateTimeOffset(package.Document.ExpiresOn.ToDateTime(new TimeOnly(23, 59, 59)), TimeSpan.Zero);
        var validUntil = now.AddDays(definition.ValidityDays) < documentEnd ? now.AddDays(definition.ValidityDays) : documentEnd;
        // ADR-061 decision 3: the residency country's approval ends with the residence permit.
        if (package.Applicant.Residence is { } residence && string.Equals(residence.Country, node.CountryValue, StringComparison.OrdinalIgnoreCase))
        {
            var permitEnd = new DateTimeOffset(residence.ValidUntil.ToDateTime(new TimeOnly(23, 59, 59)), TimeSpan.Zero);
            validUntil = permitEnd < validUntil ? permitEnd : validUntil;
        }

        var authorisation = Authorisation.Create(
            Guid.CreateVersion7(),
            node.CountryValue,
            application.Id,
            $"{node.CountryValue}A-{RandomNumberGenerator.GetString(NumberAlphabet, 10)}",
            application.SubjectId,
            application.ProductCode,
            application.DocumentNumberLookup,
            package.Document.IssuingCountry,
            now,
            validUntil,
            now);
        // ADR-061 decisions 6 and 8 (ADR-034): partially verified for this country until its border records the first
        // entry; fast-track lanes for such a traveller only where the country allows it.
        var preferences = (await settings.GetAsync(cancellationToken)).Body.Applications ?? new Settings.ApplicationPreferences();
        authorisation.PartiallyVerified = PartialVerification.IsPartialFor(package.Applicant, package.Evidence, node.CountryValue, preferences.TrustOtherConfirmations);
        authorisation.MaxEntries = definition.MaxEntries;
        authorisation.FastTrack = definition.Benefits?.FastTrackLanes == true && (!authorisation.PartiallyVerified || node.Programme.PartiallyVerified.FastTrack);
        authorisation.DocumentType = package.Document.DocumentType;
        authorisation.VisaEffect = definition.Kind != ProductKinds.LaneEnrolment;
        authorisation.NationalLinked = definition.NationalAuthorisation == NationalAuthorisationModes.Linked;
        authorisation.CredentialJws = signer.Sign(authorisation, package.Document.Number, $"{package.Applicant.GivenNames} {package.Applicant.Surname}", now);
        authorisation.DocumentNumberProtected = caseStatus.Protector.Protect(package.Document.Number);
        await wallet.EnsureStatusIndexAsync(authorisation, cancellationToken);

        var session = unitOfWork.Session;
        await session.SaveAsync(authorisation, cancellationToken);
        await session.SaveAsync(AuthorisationStatusEvent.Create(Guid.CreateVersion7(), authorisation.Id, AuthorisationStatus.Active, actor, "issued", now), cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "authorisation.issued", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), CorrelationId: application.HomeDraftId.ToString()), cancellationToken);
        await border.MarkChangedAsync(authorisation, application.HomeDraftId.ToString(), cancellationToken);
        var offer = await wallet.CreateOfferAsync(authorisation, cancellationToken);
        await caseStatus.MoveAsync(application, ApplicationStatus.Granted, actor, reason, cancellationToken, new StatusExtras(
            NextAction: "Your authorisation is ready",
            CredentialJws: authorisation.CredentialJws,
            ValidUntil: validUntil,
            WalletOffer: offer.Uri,
            WalletTxCode: offer.TxCode,
            ReasonCode: reasonLabel is null ? null : reason,
            ReasonLabel: reasonLabel,
            TravellerNote: travellerNote));
        return authorisation;
    }

    public async Task<IReadOnlyList<AuthorisationView>> ListAsync(CancellationToken cancellationToken) => (await ListPageAsync(1, 200, cancellationToken)).Items;

    /// <summary>One page, newest first, with the total; size 1 to 200.</summary>
    public async Task<(IReadOnlyList<AuthorisationView> Items, int Total)> ListPageAsync(int page, int size, CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        size = Math.Clamp(size, 1, 200);
        var session = unitOfWork.Session;
        var total = await session.Query<Authorisation>().CountAsync(cancellationToken);
        var rows = await session.Query<Authorisation>().OrderByDescending(a => a.IssuedAt).ThenBy(a => a.Id).Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken);
        var applicationIds = rows.Select(r => r.ApplicationId).ToList();
        var numbers = (await session.Query<DestinationApplication>().Where(a => applicationIds.Contains(a.Id)).Select(a => new { a.Id, a.ApplicationNumber }).ToListAsync(cancellationToken))
            .ToDictionary(a => a.Id, a => a.ApplicationNumber);
        return (rows.Select(a => ToView(a, numbers.GetValueOrDefault(a.ApplicationId, string.Empty))).ToList(), total);
    }

    public async Task ChangeStatusAsync(Guid authorisationId, AuthorisationStatus status, string actor, string reason, CancellationToken cancellationToken)
    {
        if (status is not (AuthorisationStatus.Revoked or AuthorisationStatus.Suspended or AuthorisationStatus.Active))
        {
            throw ServiceProblemException.Invalid("bad-status", "officers may revoke, suspend or reinstate");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw ServiceProblemException.Invalid("reason-required", "a reason is required");
        }

        var session = unitOfWork.Session;
        var authorisation = await session.GetAsync<Authorisation>(authorisationId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("authorisation");
        if (authorisation.Status == AuthorisationStatus.Revoked)
        {
            throw ServiceProblemException.Conflict("revoked", "a revoked authorisation cannot change");
        }

        if (status == AuthorisationStatus.Active && authorisation.Status != AuthorisationStatus.Suspended)
        {
            throw ServiceProblemException.Conflict("not-suspended", "only a suspended authorisation can be reinstated");
        }

        await SetStatusAsync(authorisation, status, actor, reason, cancellationToken);
        var offer = status == AuthorisationStatus.Active ? await wallet.CreateOfferAsync(authorisation, cancellationToken) : null;
        if (offer is null)
        {
            await wallet.WithdrawOffersAsync(authorisation.Id, cancellationToken);
        }

        var application = await session.GetAsync<DestinationApplication>(authorisation.ApplicationId, cancellationToken);
        var travellerStatus = status switch
        {
            AuthorisationStatus.Revoked => DraftStatus.Revoked,
            AuthorisationStatus.Suspended => DraftStatus.Revoked,
            _ => DraftStatus.Granted,
        };
        await caseStatus.NotifyHomeAsync(application, new StatusExtras(
            NextAction: status == AuthorisationStatus.Active ? "Your authorisation is valid again" : $"The destination {status.ToString().ToLowerInvariant()} your authorisation",
            ReasonCode: status == AuthorisationStatus.Active ? null : $"authorisation-{status.ToString().ToLowerInvariant()}",
            CredentialJws: status == AuthorisationStatus.Active ? authorisation.CredentialJws : null,
            ValidUntil: authorisation.ValidUntil,
            TravellerStatus: travellerStatus,
            WalletOffer: offer?.Uri,
            WalletTxCode: offer?.TxCode), cancellationToken);
    }

    /// <summary>
    /// The national ETA or eVisa system revoked (or suspended) its record (ADR-033 R2). The linked VNTI
    /// authorisation follows with reason national-system; an unknown reference changes nothing.
    /// </summary>
    public async Task<bool> NationalRevocationAsync(SvcNationalAuthorisation national, NationalRevocationInput input, CancellationToken cancellationToken)
    {
        var status = input.Status?.ToLowerInvariant() switch
        {
            "revoked" => AuthorisationStatus.Revoked,
            "suspended" => AuthorisationStatus.Suspended,
            _ => throw ServiceProblemException.Invalid("status", "status must be revoked or suspended"),
        };
        var found = await national.FindByReferenceAsync(input.Reference, cancellationToken);
        if (found is null)
        {
            return false;
        }

        if (found.Status == AuthorisationStatus.Revoked || found.Status == status)
        {
            return true;
        }

        var reason = string.IsNullOrWhiteSpace(input.Reason) ? "national-system" : $"national-system: {input.Reason.Trim()}";
        await ChangeStatusAsync(found.Id, status, SvcNationalAuthorisation.Actor, reason[..Math.Min(reason.Length, 500)], cancellationToken);
        return true;
    }

    /// <summary>Marks an authorisation past its validity as Expired and tells the traveller (scheduled job).</summary>
    public async Task ExpireAsync(Guid authorisationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var authorisation = await session.GetAsync<Authorisation>(authorisationId, LockMode.Upgrade, cancellationToken);
        if (authorisation is null
            || authorisation.Status is AuthorisationStatus.Expired or AuthorisationStatus.Revoked
            || authorisation.ValidUntil > timeProvider.GetUtcNow())
        {
            return;
        }

        await SetStatusAsync(authorisation, AuthorisationStatus.Expired, "scheduler", "validity period ended", cancellationToken);
        await wallet.WithdrawOffersAsync(authorisation.Id, cancellationToken);
        var application = await session.GetAsync<DestinationApplication>(authorisation.ApplicationId, cancellationToken);
        await caseStatus.NotifyHomeAsync(application, new StatusExtras(
            NextAction: "This authorisation has expired. Apply again for a new trip.",
            ReasonCode: "authorisation-expired",
            ValidUntil: authorisation.ValidUntil,
            TravellerStatus: DraftStatus.Expired), cancellationToken);
    }

    /// <summary>The traveller replaced the document: every active authorisation of the subject needs re-link.</summary>
    public async Task DocumentChangedAsync(DocumentChangedV1 notice, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var active = await session.Query<Authorisation>().Where(a => a.SubjectId == notice.SubjectId && a.Status == AuthorisationStatus.Active).ToListAsync(cancellationToken);
        foreach (var authorisation in active)
        {
            await SetStatusAsync(authorisation, AuthorisationStatus.RequiresRelink, "home-service", "travel document replaced", cancellationToken);
            await wallet.WithdrawOffersAsync(authorisation.Id, cancellationToken);
            var application = await session.GetAsync<DestinationApplication>(authorisation.ApplicationId, cancellationToken);
            await caseStatus.NotifyHomeAsync(application, new StatusExtras(
                NextAction: "Your passport changed. Re-link this authorisation to the new passport.",
                ValidUntil: authorisation.ValidUntil,
                TravellerStatus: DraftStatus.RequiresRelink), cancellationToken);
        }
    }

    /// <summary>
    /// Binds the authorisation to the new document when its evidence holds: document authenticity and
    /// face match passed, and the new document is valid for the remaining period. Otherwise it stays
    /// in RequiresRelink and the traveller is told to contact the destination.
    /// </summary>
    public async Task RelinkAsync(RelinkRequestV1 request, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.Query<DestinationApplication>().SingleOrDefaultAsync(a => a.HomeDraftId == request.DraftId, cancellationToken);
        if (application is null || application.SubjectId != request.SubjectId)
        {
            return;
        }

        var authorisation = await session.Query<Authorisation>().SingleOrDefaultAsync(a => a.ApplicationId == application.Id, cancellationToken);
        if (authorisation is null || authorisation.Status != AuthorisationStatus.RequiresRelink)
        {
            return;
        }

        bool Passed(string kind) => request.Evidence.Any(e => e.Kind == kind && e.Outcome == "Passed");
        var documentEnd = new DateTimeOffset(request.Document.ExpiresOn.ToDateTime(new TimeOnly(23, 59, 59)), TimeSpan.Zero);
        if (!Passed("DocumentAuthenticity") || !Passed("FaceMatch") || request.Document.ChipStatus == "Failed")
        {
            await audit.AppendAsync(session, new AuditEntry("home-service", "authorisation.relink-refused", AuditOutcomes.Denied, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: "new document evidence did not pass"), cancellationToken);
            await caseStatus.NotifyHomeAsync(application, new StatusExtras(
                NextAction: "Re-link could not be completed automatically. Contact the destination authority.",
                ReasonCode: "relink-evidence-insufficient",
                TravellerStatus: DraftStatus.RequiresRelink), cancellationToken);
            return;
        }

        var now = timeProvider.GetUtcNow();
        authorisation.DocumentNumberLookup = caseStatus.Protector.Lookup(request.Document.Number);
        authorisation.DocumentIssuingCountry = request.Document.IssuingCountry;
        application.DocumentNumberLookup = authorisation.DocumentNumberLookup;
        var package = caseStatus.ReadPackage(application);
        authorisation.ValidUntil = authorisation.ValidUntil < documentEnd ? authorisation.ValidUntil : documentEnd;
        authorisation.CredentialJws = signer.Sign(authorisation, request.Document.Number, $"{package.Applicant.GivenNames} {package.Applicant.Surname}", now);
        authorisation.DocumentNumberProtected = caseStatus.Protector.Protect(request.Document.Number);
        authorisation.IssuedAt = now;
        await SetStatusAsync(authorisation, AuthorisationStatus.Active, "home-service", "re-linked to replacement document", cancellationToken);
        var offer = await wallet.CreateOfferAsync(authorisation, cancellationToken);
        await caseStatus.NotifyHomeAsync(application, new StatusExtras(
            NextAction: "Your authorisation is linked to your new passport",
            CredentialJws: authorisation.CredentialJws,
            ValidUntil: authorisation.ValidUntil,
            TravellerStatus: DraftStatus.Granted,
            WalletOffer: offer.Uri,
            WalletTxCode: offer.TxCode), cancellationToken);
    }

    /// <summary>
    /// The traveller lost a device (ADR-028): every wallet copy of this application's authorisation is
    /// cancelled by retiring its status list position for good; a new position and a fresh offer follow.
    /// The compact credential and checks by passport are not affected.
    /// </summary>
    public async Task WalletResetAsync(WalletResetV1 request, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.Query<DestinationApplication>().SingleOrDefaultAsync(a => a.HomeDraftId == request.DraftId, cancellationToken);
        if (application is null || application.SubjectId != request.SubjectId)
        {
            return;
        }

        var authorisation = await session.Query<Authorisation>().SingleOrDefaultAsync(a => a.ApplicationId == application.Id, cancellationToken);
        if (authorisation is null)
        {
            return;
        }

        await session.LockAsync(authorisation, LockMode.Upgrade, cancellationToken);
        await wallet.RetireStatusIndexAsync(authorisation, "wallet reset by the traveller (lost or replaced device)", cancellationToken);
        await audit.AppendAsync(session, new AuditEntry("home-service", "authorisation.wallet-reset", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: "every wallet copy cancelled", CorrelationId: application.HomeDraftId.ToString()), cancellationToken);
        var offer = authorisation.Status == AuthorisationStatus.Active && authorisation.ValidUntil > timeProvider.GetUtcNow()
            ? await wallet.CreateOfferAsync(authorisation, cancellationToken)
            : null;
        if (offer is null)
        {
            await wallet.WithdrawOffersAsync(authorisation.Id, cancellationToken);
            return;
        }

        await caseStatus.NotifyHomeAsync(application, new StatusExtras(
            NextAction: "Wallet copies were cancelled. Add the authorisation to your new device.",
            CredentialJws: authorisation.CredentialJws,
            ValidUntil: authorisation.ValidUntil,
            TravellerStatus: DraftStatus.Granted,
            WalletOffer: offer.Uri,
            WalletTxCode: offer.TxCode), cancellationToken);
    }

    /// <summary>
    /// The traveller changed the employer this destination received (ADR-028). The package keeps the new
    /// value and, where an authorisation is active, an officer gets a review task. Nothing changes status by itself.
    /// </summary>
    public async Task EmployerChangedAsync(EmployerChangedV1 notice, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.Query<DestinationApplication>().SingleOrDefaultAsync(a => a.HomeDraftId == notice.DraftId, cancellationToken);
        if (application is null || application.SubjectId != notice.SubjectId || application.ContentRedactedAt is not null)
        {
            return;
        }

        await session.LockAsync(application, LockMode.Upgrade, cancellationToken);
        var package = caseStatus.ReadPackage(application);
        if (package.Employer is null)
        {
            return;
        }

        application.PackageProtected = caseStatus.ProtectPackage(package with { Employer = notice.Employer });
        var active = await session.Query<Authorisation>().AnyAsync(a => a.ApplicationId == application.Id && a.Status == AuthorisationStatus.Active, cancellationToken);
        if (active && !await session.Query<ReviewTask>().AnyAsync(t => t.ApplicationId == application.Id && t.StepId == EmployerChangeStep && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed), cancellationToken))
        {
            var instance = await session.Query<WorkflowInstance>().SingleAsync(i => i.ApplicationId == application.Id, cancellationToken);
            await session.SaveAsync(ReviewTask.Create(Guid.CreateVersion7(), application.Id, instance.Id, EmployerChangeStep, Core.Services.Security.Roles.Officer, timeProvider.GetUtcNow()), cancellationToken);
        }

        await audit.AppendAsync(session, new AuditEntry("home-service", "application.employer-changed", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), TargetId: application.Id.ToString(), Reason: active ? "review task opened; authorisation unchanged until an officer acts" : "recorded", Purpose: MessagePurposes.AuthorisationMaintenance, CorrelationId: application.HomeDraftId.ToString()), cancellationToken);
    }

    /// <summary>An officer closes the employer change review with a note (the authorisation is changed only through the status endpoint).</summary>
    public async Task CompleteEmployerReviewAsync(Guid applicationId, string note, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(note) || note.Length > 1000)
        {
            throw ServiceProblemException.Invalid("note", "a note of up to 1000 characters is required");
        }

        var session = unitOfWork.Session;
        var tasks = await session.Query<ReviewTask>().Where(t => t.ApplicationId == applicationId && t.StepId == EmployerChangeStep && (t.Status == ReviewTaskStatus.Open || t.Status == ReviewTaskStatus.Claimed)).ToListAsync(cancellationToken);
        if (tasks.Count == 0)
        {
            throw ServiceProblemException.Conflict("no-review", "there is no open employer change review on this application");
        }

        var now = timeProvider.GetUtcNow();
        foreach (var task in tasks)
        {
            task.Status = ReviewTaskStatus.Completed;
            task.CompletedAt = now;
        }

        await audit.AppendAsync(session, new AuditEntry(actor, "application.employer-review-completed", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), TargetId: applicationId.ToString(), Reason: note.Trim()), cancellationToken);
    }

    public const string EmployerChangeStep = "employer-change";

    private async Task SetStatusAsync(Authorisation authorisation, AuthorisationStatus status, string actor, string reason, CancellationToken cancellationToken)
    {
        authorisation.Status = status;
        var session = unitOfWork.Session;
        await session.SaveAsync(AuthorisationStatusEvent.Create(Guid.CreateVersion7(), authorisation.Id, status, actor, reason, timeProvider.GetUtcNow()), cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "authorisation.status-changed", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"{status}: {reason}"), cancellationToken);
        await border.MarkChangedAsync(authorisation, authorisation.ApplicationId.ToString(), cancellationToken);
    }

    private static AuthorisationView ToView(Authorisation a, string applicationNumber) =>
        new(a.Id, a.AuthorisationNumber, a.ApplicationId, applicationNumber, a.ProductCode, a.Status, a.ValidFrom, a.ValidUntil, a.IssuedAt, BorderSyncView.Of(a), a.FastTrack, a.DocumentType, a.VisaEffect, NationalSyncView.Of(a), a.PartiallyVerified);
}
