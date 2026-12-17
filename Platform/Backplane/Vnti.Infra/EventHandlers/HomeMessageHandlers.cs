using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Cards;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.EventHandlers;

public sealed class StatusChangedHandler(SvcSubmissions submissions) : IMessageHandler
{
    public string MessageType => MessageTypes.StatusChanged;

    public string Purpose => MessagePurposes.StatusNotification;

    public StoreKind Store => StoreKind.Vault;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        submissions.ApplyStatusAsync(message.Sender, message.Read<StatusChangedV1>(), cancellationToken);
}

public sealed class ProductPublishedHandler(SvcCatalogue catalogue) : IMessageHandler
{
    public string MessageType => MessageTypes.ProductPublished;

    public string Purpose => MessagePurposes.CataloguePublication;

    public StoreKind Store => StoreKind.Home;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        catalogue.MirrorAsync(message.Sender, message.Read<ProductPublishedV1>(), cancellationToken);
}

public sealed class CarrierPolicyPublishedHandler(SvcCatalogue catalogue) : IMessageHandler
{
    public string MessageType => MessageTypes.CarrierPolicyPublished;

    public string Purpose => MessagePurposes.CataloguePublication;

    public StoreKind Store => StoreKind.Home;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        catalogue.MirrorCarrierPolicyAsync(message.Sender, message.Read<CarrierPolicyV1>(), cancellationToken);
}

public sealed class DataAccessRequestHandler(SvcDataAccessRouting routing) : IMessageHandler
{
    public string MessageType => MessageTypes.DataAccessRequest;

    public string Purpose => MessagePurposes.CrossBorderDataRequest;

    public StoreKind Store => StoreKind.Vault;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        routing.RouteRequestAsync(message.Sender, message.Read<DataAccessRequestV1>(), cancellationToken);
}

public sealed class DataAccessResponseRouteHandler(SvcDataAccessRouting routing) : IMessageHandler
{
    public string MessageType => MessageTypes.DataAccessResponse;

    public string Purpose => MessagePurposes.CrossBorderDataRequest;

    public StoreKind Store => StoreKind.Vault;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        routing.RouteResponseAsync(message.Sender, message.Read<DataAccessResponseV1>(), cancellationToken);
}

/// <summary>Sends traveller notifications after commit. A provider failure makes the relay retry later.</summary>
public sealed class NotifyTravellerHandler(UnitOfWork vault, INotificationProvider notifications) : IMessageHandler
{
    public string MessageType => MessageTypes.NotifyTraveller;

    public string Purpose => MessagePurposes.TravellerNotification;

    public StoreKind Store => StoreKind.Vault;

    public bool AcceptsFrom(string sender) => sender == OutboxMessage.LocalRecipient;

    public async Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        var notice = message.Read<NotifyTravellerV1>();
        var account = await vault.Session.GetAsync<UserAccount>(notice.AccountId, cancellationToken);
        if (account is not null)
        {
            await notifications.SendAsync(account.Email, notice.Subject, notice.Body, cancellationToken);
        }
    }
}

/// <summary>ADR-034 decision 5: a destination recorded a first-time visitor's first entry.</summary>
public sealed class FirstEntryRecordedHandler(SvcProfile profiles) : IMessageHandler
{
    public string MessageType => MessageTypes.FirstEntryRecorded;

    public string Purpose => MessagePurposes.StatusNotification;

    public StoreKind Store => StoreKind.Vault;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        profiles.RecordFirstEntryAsync(message.Sender, message.Read<FirstEntryRecordedV1>(), cancellationToken);
}

/// <summary>ADR-041: a destination answered the pre-travel check of a declared trip.</summary>
public sealed class TripCheckResultHandler(SvcTrips trips) : IMessageHandler
{
    public string MessageType => MessageTypes.TripCheckResult;

    public string Purpose => MessagePurposes.PreTravelCheck;

    public StoreKind Store => StoreKind.Vault;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        trips.ApplyResultAsync(message.Sender, message.Read<TripCheckResultV1>(), cancellationToken);
}

/// <summary>ADR-041: a destination asks this service, as issuer of the record, whether it still stands before a trip.</summary>
public sealed class IssuerConsultationRequestHandler(SvcTrips trips) : IMessageHandler
{
    public string MessageType => MessageTypes.IssuerConsultationRequest;

    public string Purpose => MessagePurposes.PreTravelCheck;

    public StoreKind Store => StoreKind.Vault;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        trips.AnswerConsultationAsync(message.Sender, message.Read<IssuerConsultationRequestV1>(), cancellationToken);
}

public sealed class DisclosureNoticeHandler(SvcDisclosureLog log) : IMessageHandler
{
    public string MessageType => MessageTypes.DisclosureNotice;

    public string Purpose => MessagePurposes.DisclosureLog;

    public StoreKind Store => StoreKind.Vault;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        log.RecordAsync(message.Sender, message.Read<DisclosureNoticeV1>(), cancellationToken);
}

public sealed class CountryProfileHandler(SvcCatalogue catalogue) : IMessageHandler
{
    public string MessageType => MessageTypes.CountryProfile;

    public string Purpose => MessagePurposes.CataloguePublication;

    public StoreKind Store => StoreKind.Home;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        catalogue.MirrorCountryProfileAsync(message.Sender, message.Read<CountryProfileV1>(), cancellationToken);
}

public sealed class HomeAttestationResultHandler(SvcHomeAttestationRequests requests) : IMessageHandler
{
    public string MessageType => MessageTypes.HomeAttestationResult;

    public string Purpose => MessagePurposes.HomeAttestation;

    public StoreKind Store => StoreKind.Vault;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        requests.ApplyResultAsync(message.Sender, message.Read<HomeAttestationResultV1>(), cancellationToken);
}

/// <summary>ADR-047: this country's own node says what it now grants another member. No other sender may.</summary>
public sealed class CountryGrantChangedHandler(SvcCountryGrants grants, HomeSettings home) : IMessageHandler
{
    public string MessageType => MessageTypes.CountryGrantChanged;

    public string Purpose => MessagePurposes.CountryAccess;

    public StoreKind Store => StoreKind.Home;

    public bool AcceptsFrom(string sender) => sender == Deployments.Node(home.Country);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        grants.MirrorAsync(message.Read<CountryGrantChangedV1>(), cancellationToken);
}

/// <summary>ADR-035: a destination's workflow asks this home service to put a grant on the traveller's card.</summary>
public sealed class CardIssuanceRequestedHandler(SvcCards cards) : IMessageHandler
{
    public string MessageType => MessageTypes.CardIssuanceRequested;

    public string Purpose => MessagePurposes.StatusNotification;

    public StoreKind Store => StoreKind.Vault;

    public bool AcceptsFrom(string sender) => Deployments.IsNode(sender);

    public Task HandleAsync(IncomingMessage message, CancellationToken cancellationToken) =>
        cards.IssueAsync(message.Sender, message.Read<CardIssuanceRequestedV1>(), cancellationToken);
}
