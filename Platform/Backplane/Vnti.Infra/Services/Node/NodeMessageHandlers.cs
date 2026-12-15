using Vnti.Core.Domain.Messaging;
using Vnti.Core.Domain.Shared;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Messaging;

namespace Vnti.Infra.Services.Node;

// Message handlers of a National Node. Hub messages are accepted from the hub only; local messages
// from this process only. Each runs in the dispatcher's transaction with the inbox row.

public sealed class SubmissionPackageHandler(SvcIntake intake) : IMessageHandler
{
    public string MessageType => MessageTypes.SubmissionPackage;

    public string Purpose => MessagePurposes.ApplicationProcessing;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == Deployments.Hub;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        intake.ReceiveAsync(message.Read<SubmissionPackageV1>(), cancellationToken);
}

public sealed class ApplicantResponseHandler(SvcCaseReview review) : IMessageHandler
{
    public string MessageType => MessageTypes.ApplicantResponse;

    public string Purpose => MessagePurposes.ApplicationProcessing;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == Deployments.Hub;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        review.ApplicantRespondedAsync(message.Read<ApplicantResponseV1>(), cancellationToken);
}

public sealed class WithdrawHandler(SvcCaseReview review) : IMessageHandler
{
    public string MessageType => MessageTypes.Withdraw;

    public string Purpose => MessagePurposes.ApplicationProcessing;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == Deployments.Hub;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        review.WithdrawAsync(message.Read<WithdrawV1>(), cancellationToken);
}

public sealed class ReconsiderationRequestHandler(SvcCaseReview review) : IMessageHandler
{
    public string MessageType => MessageTypes.ReconsiderationRequest;

    public string Purpose => MessagePurposes.ApplicationProcessing;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == Deployments.Hub;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        review.RequestReconsiderationAsync(message.Read<ReconsiderationRequestV1>(), cancellationToken);
}

public sealed class DocumentChangedHandler(SvcAuthorisations authorisations) : IMessageHandler
{
    public string MessageType => MessageTypes.DocumentChanged;

    public string Purpose => MessagePurposes.AuthorisationMaintenance;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == Deployments.Hub;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        authorisations.DocumentChangedAsync(message.Read<DocumentChangedV1>(), cancellationToken);
}

public sealed class RelinkRequestHandler(SvcAuthorisations authorisations) : IMessageHandler
{
    public string MessageType => MessageTypes.RelinkRequest;

    public string Purpose => MessagePurposes.AuthorisationMaintenance;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == Deployments.Hub;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        authorisations.RelinkAsync(message.Read<RelinkRequestV1>(), cancellationToken);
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

public sealed class DataAccessForwardHandler(SvcCrossBorder crossBorder) : IMessageHandler
{
    public string MessageType => MessageTypes.DataAccessForward;

    public string Purpose => MessagePurposes.CrossBorderDataRequest;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == Deployments.Hub;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        crossBorder.ReceiveAsync(message.Read<DataAccessForwardV1>(), cancellationToken);
}

public sealed class DataAccessAnswerHandler(SvcCrossBorder crossBorder) : IMessageHandler
{
    public string MessageType => MessageTypes.DataAccessResponse;

    public string Purpose => MessagePurposes.CrossBorderDataRequest;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == Deployments.Hub;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        crossBorder.ReceiveResponseAsync(message.Read<DataAccessResponseV1>(), cancellationToken);
}

public sealed class HomeAttestationRequestHandler(SvcHomeAttestations homeAttestations) : IMessageHandler
{
    public string MessageType => MessageTypes.HomeAttestationRequest;

    public string Purpose => MessagePurposes.HomeAttestation;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == Deployments.Hub;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        homeAttestations.ReceiveAsync(message.Read<HomeAttestationRequestV1>(), cancellationToken);
}

public sealed class EmployerChangedHandler(SvcAuthorisations authorisations) : IMessageHandler
{
    public string MessageType => MessageTypes.EmployerChanged;

    public string Purpose => MessagePurposes.AuthorisationMaintenance;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == Deployments.Hub;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        authorisations.EmployerChangedAsync(message.Read<EmployerChangedV1>(), cancellationToken);
}

public sealed class WalletResetHandler(SvcAuthorisations authorisations) : IMessageHandler
{
    public string MessageType => MessageTypes.WalletReset;

    public string Purpose => MessagePurposes.AuthorisationMaintenance;

    public StoreKind Store => StoreKind.Node;

    public bool AcceptsFrom(string sender) => sender == Deployments.Hub;

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        authorisations.WalletResetAsync(message.Read<WalletResetV1>(), cancellationToken);
}
