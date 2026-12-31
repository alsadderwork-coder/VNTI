using System.Linq.Expressions;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Workflow;
using Vnti.Infra.Settings;

namespace Vnti.Infra.EventHandlers;

// Message handlers of a National Node. Traveller-side messages come from a participating country's home service
// (ADR-031); a message about an existing application is accepted only from the home service that sent it. Local
// messages from this process only. Each runs in the dispatcher's transaction with the inbox row.

public sealed class SubmissionPackageHandler(SvcIntake intake) : IMessageHandler
{
    public string MessageType => MessageTypes.SubmissionPackage;

    public string Purpose => MessagePurposes.ApplicationProcessing;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsHome(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        intake.ReceiveAsync(message.Read<SubmissionPackageV1>(), message.Sender, cancellationToken);
}

public sealed class ApplicantResponseHandler(SvcCaseReview review, UnitOfWork unitOfWork) : IMessageHandler
{
    public string MessageType => MessageTypes.ApplicantResponse;

    public string Purpose => MessagePurposes.ApplicationProcessing;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsHome(sender);

    public async Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        var body = message.Read<ApplicantResponseV1>();
        await HomeOwnership.EnsureAsync(unitOfWork, a => a.HomeDraftId == body.DraftId, message.Sender, cancellationToken);
        await review.ApplicantRespondedAsync(body, cancellationToken);
    }
}

public sealed class WithdrawHandler(SvcCaseReview review, UnitOfWork unitOfWork) : IMessageHandler
{
    public string MessageType => MessageTypes.Withdraw;

    public string Purpose => MessagePurposes.ApplicationProcessing;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsHome(sender);

    public async Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        var body = message.Read<WithdrawV1>();
        await HomeOwnership.EnsureAsync(unitOfWork, a => a.HomeDraftId == body.DraftId, message.Sender, cancellationToken);
        await review.WithdrawAsync(body, cancellationToken);
    }
}

/// <summary>ADR-084: an application discarded unpaid and paid after all is worked on again.</summary>
public sealed class ReinstateHandler(SvcPayments payments, UnitOfWork unitOfWork) : IMessageHandler
{
    public string MessageType => MessageTypes.Reinstate;

    public string Purpose => MessagePurposes.ApplicationProcessing;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsHome(sender);

    public async Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        var body = message.Read<ReinstateV1>();
        await HomeOwnership.EnsureAsync(unitOfWork, a => a.HomeDraftId == body.DraftId, message.Sender, cancellationToken);
        await payments.ReinstateAsync(body.DraftId, cancellationToken);
    }
}

public sealed class ReconsiderationRequestHandler(SvcCaseReview review, UnitOfWork unitOfWork) : IMessageHandler
{
    public string MessageType => MessageTypes.ReconsiderationRequest;

    public string Purpose => MessagePurposes.ApplicationProcessing;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsHome(sender);

    public async Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        var body = message.Read<ReconsiderationRequestV1>();
        await HomeOwnership.EnsureAsync(unitOfWork, a => a.HomeDraftId == body.DraftId, message.Sender, cancellationToken);
        await review.RequestReconsiderationAsync(body, cancellationToken);
    }
}

public sealed class DocumentChangedHandler(SvcAuthorisations authorisations, UnitOfWork unitOfWork) : IMessageHandler
{
    public string MessageType => MessageTypes.DocumentChanged;

    public string Purpose => MessagePurposes.AuthorisationMaintenance;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsHome(sender);

    public async Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        var body = message.Read<DocumentChangedV1>();
        await HomeOwnership.EnsureAsync(unitOfWork, a => a.SubjectId == body.SubjectId, message.Sender, cancellationToken);
        await authorisations.DocumentChangedAsync(body, cancellationToken);
    }
}

public sealed class RelinkRequestHandler(SvcAuthorisations authorisations, UnitOfWork unitOfWork) : IMessageHandler
{
    public string MessageType => MessageTypes.RelinkRequest;

    public string Purpose => MessagePurposes.AuthorisationMaintenance;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsHome(sender);

    public async Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        var body = message.Read<RelinkRequestV1>();
        await HomeOwnership.EnsureAsync(unitOfWork, a => a.HomeDraftId == body.DraftId, message.Sender, cancellationToken);
        await authorisations.RelinkAsync(body, cancellationToken);
    }
}

public sealed class WorkflowAdvanceHandler(SvcWorkflowRuntime workflow) : IMessageHandler
{
    public string MessageType => MessageTypes.WorkflowAdvance;

    public string Purpose => MessagePurposes.ApplicationProcessing;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == OutboxMessage.LocalRecipient;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        workflow.AdvanceAsync(message.Read<WorkflowAdvanceV1>().ApplicationId, cancellationToken);
}

public sealed class BorderWriteBackHandler(SvcBorderWriteBack border) : IMessageHandler
{
    public string MessageType => MessageTypes.BorderWriteBack;

    public string Purpose => MessagePurposes.ApplicationProcessing;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == OutboxMessage.LocalRecipient;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        border.SyncAsync(message.Read<BorderWriteBackV1>().AuthorisationId, cancellationToken);
}

public sealed class NationalAuthorisationSyncHandler(SvcNationalAuthorisation national) : IMessageHandler
{
    public string MessageType => MessageTypes.NationalAuthorisationSync;

    public string Purpose => MessagePurposes.ApplicationProcessing;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == OutboxMessage.LocalRecipient;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        national.SyncAsync(message.Read<NationalAuthorisationSyncV1>().AuthorisationId, cancellationToken);
}

/// <summary>ADR-066: another member's node asks this node directly; never through a home service.</summary>
public sealed class CountryRequestHandler(SvcCrossBorder crossBorder) : IMessageHandler
{
    public string MessageType => MessageTypes.CountryRequest;

    public string Purpose => MessagePurposes.CrossBorderDataRequest;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        crossBorder.ReceiveRequestAsync(message.Sender, message.Read<CountryRequestV1>(), cancellationToken);
}

public sealed class CountryRequestAcknowledgedHandler(SvcCrossBorder crossBorder) : IMessageHandler
{
    public string MessageType => MessageTypes.CountryRequestAcknowledged;

    public string Purpose => MessagePurposes.CrossBorderDataRequest;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        crossBorder.ReceiveAcknowledgementAsync(message.Sender, message.Read<CountryRequestAcknowledgedV1>(), cancellationToken);
}

public sealed class DataAccessAnswerHandler(SvcCrossBorder crossBorder) : IMessageHandler
{
    public string MessageType => MessageTypes.DataAccessResponse;

    public string Purpose => MessagePurposes.CrossBorderDataRequest;

    public StoreKind Store => StoreKind.Node;

    // ADR-066: the provider node answers directly; answers to requests from before it still come through a home service.
    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender) || Deployments.IsHome(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        crossBorder.ReceiveResponseAsync(message.Read<DataAccessResponseV1>(), message.Sender, cancellationToken);
}

public sealed class EmployerChangedHandler(SvcAuthorisations authorisations, UnitOfWork unitOfWork) : IMessageHandler
{
    public string MessageType => MessageTypes.EmployerChanged;

    public string Purpose => MessagePurposes.AuthorisationMaintenance;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsHome(sender);

    public async Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        var body = message.Read<EmployerChangedV1>();
        await HomeOwnership.EnsureAsync(unitOfWork, a => a.HomeDraftId == body.DraftId, message.Sender, cancellationToken);
        await authorisations.EmployerChangedAsync(body, cancellationToken);
    }
}

public sealed class WalletResetHandler(SvcAuthorisations authorisations, UnitOfWork unitOfWork) : IMessageHandler
{
    public string MessageType => MessageTypes.WalletReset;

    public string Purpose => MessagePurposes.AuthorisationMaintenance;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsHome(sender);

    public async Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        var body = message.Read<WalletResetV1>();
        await HomeOwnership.EnsureAsync(unitOfWork, a => a.HomeDraftId == body.DraftId, message.Sender, cancellationToken);
        await authorisations.WalletResetAsync(body, cancellationToken);
    }
}

/// <summary>ADR-031: only the home service that sent an application may send messages about it.</summary>
/// <summary>ADR-041: a traveller declared a trip under an application of this destination.</summary>
public sealed class TripDeclaredHandler(SvcTripChecks trips) : IMessageHandler
{
    public string MessageType => MessageTypes.TripDeclared;

    public string Purpose => MessagePurposes.PreTravelCheck;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsHome(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        trips.ReceiveAsync(message.Sender, message.Read<TripDeclaredV1>(), cancellationToken);
}

/// <summary>ADR-098: the traveller cancelled a declared trip.</summary>
public sealed class TripCancelledHandler(SvcTripChecks trips) : IMessageHandler
{
    public string MessageType => MessageTypes.TripCancelled;

    public string Purpose => MessagePurposes.PreTravelCheck;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsHome(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        trips.CancelAsync(message.Sender, message.Read<TripCancelledV1>(), cancellationToken);
}

/// <summary>ADR-074: a traveller asks for an entry right under an application of this destination.</summary>
public sealed class EntryRightRequestedHandler(Services.Trips.SvcEntryRights rights) : IMessageHandler
{
    public string MessageType => MessageTypes.EntryRightRequested;

    public string Purpose => MessagePurposes.PreTravelCheck;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsHome(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        rights.RequestAsync(message.Sender, message.Read<EntryRightRequestedV1>(), cancellationToken);
}

/// <summary>ADR-074: a paid entry right goes to the country's eVisa system at once; failures are retried by the jobs pass.</summary>
public sealed class EntryRightApplyHandler(Services.Trips.SvcEntryRights rights) : IMessageHandler
{
    public string MessageType => MessageTypes.EntryRightApply;

    public string Purpose => MessagePurposes.PreTravelCheck;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == OutboxMessage.LocalRecipient;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        rights.ProcessAsync(message.Read<EntryRightApplyV1>().EntryRightId, cancellationToken);
}

/// <summary>ADR-041: the traveller's home service answered consultIssuer; the waiting run continues.</summary>
public sealed class IssuerConsultationResultHandler(SvcTripChecks trips, SvcWorkflowRuntime runtime) : IMessageHandler
{
    public string MessageType => MessageTypes.IssuerConsultationResult;

    public string Purpose => MessagePurposes.PreTravelCheck;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsHome(sender);

    public async Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        var applicationId = await trips.RecordIssuerAnswerAsync(message.Sender, message.Read<IssuerConsultationResultV1>(), cancellationToken);
        await runtime.SignalAsync(applicationId, Core.Services.Catalogue.SystemEvents.IssuerAnswered, message.Sender, system: true, cancellationToken);
    }
}

internal static class HomeOwnership
{
    public static async Task EnsureAsync(UnitOfWork unitOfWork, Expression<Func<DestinationApplication, bool>> application, string sender, CancellationToken cancellationToken)
    {
        var homes = await unitOfWork.Session.Query<DestinationApplication>().Where(application).Select(a => a.HomeDeployment).Distinct().ToListAsync(cancellationToken);
        if (homes.Any(h => h != sender))
        {
            throw new InvalidOperationException($"{sender} is not the home service of this application.");
        }
    }
}

/// <summary>O38: the provider asks this node, the requester, to clarify a request.</summary>
public sealed class CountryRequestClarificationHandler(SvcCrossBorder crossBorder) : IMessageHandler
{
    public string MessageType => MessageTypes.CountryRequestClarification;

    public string Purpose => MessagePurposes.CrossBorderDataRequest;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        crossBorder.ReceiveClarificationAsync(message.Sender, message.Read<CountryRequestClarificationV1>(), cancellationToken);
}

/// <summary>O38: the requester's clarification reaches this node, the provider.</summary>
public sealed class CountryRequestClarifiedHandler(SvcCrossBorder crossBorder) : IMessageHandler
{
    public string MessageType => MessageTypes.CountryRequestClarified;

    public string Purpose => MessagePurposes.CrossBorderDataRequest;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        crossBorder.ReceiveClarifiedAsync(message.Sender, message.Read<CountryRequestClarifiedV1>(), cancellationToken);
}

/// <summary>O38: the requester withdrew a request this node, the provider, has not answered.</summary>
public sealed class CountryRequestWithdrawnHandler(SvcCrossBorder crossBorder) : IMessageHandler
{
    public string MessageType => MessageTypes.CountryRequestWithdrawn;

    public string Purpose => MessagePurposes.CrossBorderDataRequest;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        crossBorder.ReceiveWithdrawnAsync(message.Sender, message.Read<CountryRequestWithdrawnV1>(), cancellationToken);
}

/// <summary>ADR-097: this country's own home service says what changed in the CSCA trust store. No other sender may.</summary>
public sealed class TrustStoreChangedHandler(SvcStaffNotifications notifications, NodeSettings node) : IMessageHandler
{
    public string MessageType => MessageTypes.TrustStoreChanged;

    public string Purpose => MessagePurposes.TrustStoreMaintenance;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == Deployments.Home(node.CountryValue);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        notifications.TrustStoreChangedAsync(message.Read<TrustStoreChangedV1>(), cancellationToken);
}
