using System.Text.Json;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Notifications;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Security;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Applications;

/// <summary>What the traveller should see with a status change, beyond the status itself.</summary>
public sealed record StatusExtras(
    string? NextAction = null,
    FeeQuote? Quote = null,
    string? CheckoutUrl = null,
    InformationRequestView? InformationRequest = null,
    string? ReasonCode = null,
    string? CredentialJws = null,
    DateTimeOffset? ValidUntil = null,
    DraftStatus? TravellerStatus = null,
    string? WalletOffer = null,
    string? WalletTxCode = null,
    string? IdentityCheckUrl = null,
    LocalText? ReasonLabel = null,
    string? TravellerNote = null,
    bool PaidAfterDiscard = false,
    DateOnly? SuspendedUntil = null,
    bool Reinstated = false,
    HomeAssessmentV1? HomeAssessment = null);

/// <summary>
/// Moves applications through their lifecycle (only allowed transitions), keeps the status history
/// and the audit chain, and tells the home what the traveller may see. Also decrypts the package.
/// </summary>
public sealed class SvcCaseStatus(UnitOfWork unitOfWork, SvcAudit audit, FieldProtector protector, SvcNotificationTemplates templates, NodeSettings node, TimeProvider timeProvider)
{
    public async Task MoveAsync(DestinationApplication application, ApplicationStatus to, string actor, string? reason, CancellationToken cancellationToken, StatusExtras? extras = null)
    {
        var from = application.Status;
        if (!ApplicationLifecycle.CanMove(from, to))
        {
            throw ServiceProblemException.Conflict("bad-transition", $"an application in {from} cannot move to {to}");
        }

        var now = timeProvider.GetUtcNow();
        application.Status = to;
        application.UpdatedAt = now;
        DecisionClock.StatusChanged(application, from, to, now);
        if (ApplicationLifecycle.IsFinal(to))
        {
            application.DecidedAt = now;
        }

        if (ApplicationLifecycle.IsFinal(to) || to == ApplicationStatus.InformationRequested)
        {
            application.ResubmittedAt = null;
        }

        var session = unitOfWork.Session;
        await session.SaveAsync(ApplicationEvent.Create(Guid.CreateVersion7(), application.Id, from, to, actor, reason, now), cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "application.status-changed", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), TargetId: application.Id.ToString(), Reason: $"{from} -> {to}{(reason is null ? string.Empty : $": {reason}")}", CorrelationId: application.HomeDraftId.ToString()), cancellationToken);
        await NotifyHomeAsync(application, extras ?? new StatusExtras(), cancellationToken);
    }

    public async Task RecordInitialAsync(DestinationApplication application, string actor, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        await unitOfWork.Session.SaveAsync(ApplicationEvent.Create(Guid.CreateVersion7(), application.Id, null, application.Status, actor, "received from the traveller's home service", now), cancellationToken);
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "application.received", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), TargetId: application.Id.ToString(), Purpose: MessagePurposes.ApplicationProcessing, CorrelationId: application.HomeDraftId.ToString()), cancellationToken);
    }

    public async Task NotifyHomeAsync(DestinationApplication application, StatusExtras extras, CancellationToken cancellationToken)
    {
        var status = extras.TravellerStatus ?? ApplicationLifecycle.ToTravellerStatus(application.Status);
        if (status == DraftStatus.InAssessment && application.ResubmittedAt is not null)
        {
            // ADR-092: the traveller's answer waits for the country until it decides or asks again.
            status = DraftStatus.Resubmitted;
        }

        var shown = extras.Reinstated ? NotificationTemplateRules.Reinstated : status.ToString();
        var payload = new StatusChangedV1(
            application.HomeDraftId,
            application.ApplicationNumber,
            status.ToString(),
            extras.NextAction,
            extras.Quote,
            extras.CheckoutUrl,
            extras.InformationRequest,
            extras.ReasonCode,
            extras.CredentialJws,
            extras.ValidUntil,
            timeProvider.GetUtcNow(),
            extras.WalletOffer,
            await templates.RenderAsync(shown, new Dictionary<string, string?>
            {
                ["applicationNumber"] = application.ApplicationNumber,
                ["destination"] = node.CountryValue,
                ["status"] = status.ToString(),
                ["nextAction"] = extras.NextAction,
            }, cancellationToken),
            extras.WalletTxCode,
            extras.IdentityCheckUrl,
            extras.ReasonLabel,
            extras.TravellerNote,
            extras.PaidAfterDiscard,
            extras.SuspendedUntil,
            extras.Reinstated,
            extras.HomeAssessment);
        await unitOfWork.Session.EnqueueAsync(application.HomeDeployment, MessageTypes.StatusChanged, MessagePurposes.StatusNotification, application.HomeDraftId.ToString(), payload, timeProvider.GetUtcNow(), cancellationToken);
    }

    /// <summary>Notifies the sending home service about a submission the node did not accept (no application row exists).</summary>
    public Task NotifyNotAcceptedAsync(SubmissionPackageV1 package, string home, string reasonCode, string message, CancellationToken cancellationToken) =>
        unitOfWork.Session.EnqueueAsync(
            home,
            MessageTypes.StatusChanged,
            MessagePurposes.StatusNotification,
            package.DraftId.ToString(),
            new StatusChangedV1(package.DraftId, string.Empty, DraftStatus.NotAccepted.ToString(), message, null, null, null, reasonCode, null, null, timeProvider.GetUtcNow()),
            timeProvider.GetUtcNow(),
            cancellationToken);

    public SubmissionPackageV1 ReadPackage(DestinationApplication application) =>
        application.ContentRedactedAt is { } redacted
            ? throw ServiceProblemException.Conflict("content-removed", $"the case content was removed under the retention policy on {redacted:yyyy-MM-dd}; the decision record remains")
            : JsonSerializer.Deserialize<SubmissionPackageV1>(protector.Unprotect(application.PackageProtected), Outbox.JsonOptions)
        ?? throw new InvalidOperationException("Empty package.");

    public string ProtectPackage(SubmissionPackageV1 package) => protector.Protect(JsonSerializer.Serialize(package, Outbox.JsonOptions));

    /// <summary>ADR-090: the employers replaced since the application, newest last.</summary>
    public IReadOnlyList<PreviousEmployer> PreviousEmployers(DestinationApplication application) =>
        application.PreviousEmployersProtected is { } stored ? JsonSerializer.Deserialize<List<PreviousEmployer>>(protector.Unprotect(stored), Outbox.JsonOptions) ?? [] : [];

    public void KeepPreviousEmployer(DestinationApplication application, EmployerV1 employer, DateTimeOffset replacedAt) =>
        application.PreviousEmployersProtected = protector.Protect(JsonSerializer.Serialize(PreviousEmployers(application).Append(new PreviousEmployer(employer, replacedAt)).TakeLast(MaxPreviousEmployers), Outbox.JsonOptions));

    private const int MaxPreviousEmployers = 20;

    public string ApplicantName(DestinationApplication application) => protector.Unprotect(application.ApplicantNameProtected);

    public FieldProtector Protector => protector;
}
