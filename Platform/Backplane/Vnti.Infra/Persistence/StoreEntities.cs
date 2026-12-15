using Vnti.Core.Domain.Applications;
using Vnti.Core.Domain.Assessments;
using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Authorisations;
using Vnti.Core.Domain.Catalogue;
using Vnti.Core.Domain.Exchange;
using Vnti.Core.Domain.Identity;
using Vnti.Core.Domain.Messaging;
using Vnti.Core.Domain.Movement;
using Vnti.Core.Domain.Notifications;
using Vnti.Core.Domain.Payments;
using Vnti.Core.Domain.Shared;
using Vnti.Core.Domain.Travellers;
using Vnti.Core.Domain.Trust;
using Vnti.Core.Domain.Workflow;

namespace Vnti.Infra.Persistence;

/// <summary>
/// The explicit list of mapped entity types per store (ADR-010). Convention automapping applies to
/// these types only, never to whole assemblies. Adding an entity here requires a SQL migration and
/// an updated mapping snapshot in the same pull request.
/// </summary>
public static class StoreEntities
{
    private static readonly Type[] Common =
    [
        typeof(AuditEvent), typeof(AuditChainHead), typeof(OutboxMessage), typeof(InboxMessage),
        typeof(UserAccount), typeof(RefreshToken),
    ];

    /// <summary>Home store: platform staff accounts and the catalogue mirror. No traveller data.</summary>
    private static readonly Type[] Home = [.. Common, typeof(CatalogueEntry), typeof(CarrierPolicyEntry), typeof(TrustAnchor), typeof(CountryProfileEntry), typeof(StaffRole), typeof(PermissionOverride), typeof(Core.Domain.Settings.CountrySettingsVersion)];

    /// <summary>Vault store: traveller accounts, profiles, documents, evidence, consent and drafts.</summary>
    private static readonly Type[] Vault =
    [
        .. Common, typeof(Traveller), typeof(TravelDocument), typeof(TravellerName), typeof(EvidenceRecord), typeof(DuplicateReview),
        typeof(SubjectMapping), typeof(ConsentRecord), typeof(DestinationDraft), typeof(DataSubjectRequest), typeof(IdentityContinuityCase), typeof(DataAccessRoute), typeof(FinancialDocument), typeof(DisclosureRecord), typeof(HomeAttestationRecord), typeof(TravellerCard), typeof(CardPrintOrder),
        typeof(Core.Domain.Attachments.TravellerAttachment), typeof(Core.Domain.Trips.TravellerTrip),
    ];

    /// <summary>Node store: one country's products, cases, payments, workflow, findings and authorisations.</summary>
    private static readonly Type[] Node =
    [
        .. Common, typeof(ProductVersion), typeof(DestinationApplication), typeof(ApplicationEvent), typeof(Decision),
        typeof(InformationRequest), typeof(PaymentOrder), typeof(PaymentEvent), typeof(FeeLedgerEntry), typeof(WorkflowInstance),
        typeof(WorkflowStepLog), typeof(ReviewTask), typeof(WorkflowBranch), typeof(WorkflowWait), typeof(ExternalCheck), typeof(AssessmentFinding),
        typeof(Authorisation), typeof(AuthorisationStatusEvent), typeof(WalletOffer), typeof(WalletNonce), typeof(WalletAuthorization), typeof(WalletAccessToken), typeof(PresentationSession), typeof(Verifier), typeof(CrossBorderRequest), typeof(ScreeningHit), typeof(NotificationTemplate), typeof(CarrierPolicy), typeof(Core.Domain.Integrations.AdapterSettingChange),
        typeof(PassengerBooking), typeof(AirlineEvent), typeof(MovementEvent), typeof(MovementDiscrepancy),
        typeof(RetiredStatusIndex), typeof(HomeAttestationCase), typeof(Core.Domain.Attachments.CaseAttachment),
        typeof(WorkflowBlock), typeof(StaffRole), typeof(PermissionOverride), typeof(IntegrationClient), typeof(Core.Domain.Settings.CountrySettingsVersion),
        typeof(Core.Domain.Trips.TripCheck),
    ];

    public static IReadOnlyList<Type> For(StoreKind store) => store switch
    {
        StoreKind.Home => Home,
        StoreKind.Vault => Vault,
        StoreKind.Node => Node,
        _ => throw new ArgumentOutOfRangeException(nameof(store), store, null),
    };
}
