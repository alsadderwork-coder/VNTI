using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.NHibernate.Drivers;
using Vnti.Infra.NHibernate.Types;

namespace Vnti.Infra.NHibernate.Mapping;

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
    private static readonly Type[] Home = [.. Common, typeof(CatalogueEntry), typeof(CarrierPolicyEntry), typeof(TrustAnchor), typeof(PkdSource), typeof(PkdImportRun), typeof(CountryProfileEntry), typeof(StaffRole), typeof(PermissionOverride), typeof(CountrySettingsVersion), typeof(CountryGrant), typeof(SharedContentCopy)];

    /// <summary>Vault store: traveller accounts, profiles, documents, evidence, consent and drafts.</summary>
    private static readonly Type[] Vault =
    [
        .. Common, typeof(Traveller), typeof(TravelDocument), typeof(TravellerName), typeof(EvidenceRecord), typeof(DuplicateReview), typeof(DocumentReview), typeof(PassportChipRead),
        typeof(SubjectMapping), typeof(ConsentRecord), typeof(DestinationDraft), typeof(DataSubjectRequest), typeof(IdentityContinuityCase), typeof(DataAccessRoute), typeof(FinancialDocument), typeof(DisclosureRecord), typeof(TravellerCard), typeof(CardPrintOrder),
        typeof(TravellerAttachment), typeof(TravellerTrip), typeof(TravellerEntryRight), typeof(Submission), typeof(InPersonConfirmation),
    ];

    /// <summary>Node store: one country's products, cases, payments, workflow, findings and authorisations.</summary>
    private static readonly Type[] Node =
    [
        .. Common, typeof(ProductVersion), typeof(DestinationApplication), typeof(ApplicationEvent), typeof(Decision),
        typeof(InformationRequest), typeof(PaymentOrder), typeof(PaymentEvent), typeof(FeeLedgerEntry), typeof(WorkflowInstance),
        typeof(WorkflowStepLog), typeof(ReviewTask), typeof(WorkflowBranch), typeof(WorkflowWait), typeof(ExternalCheck), typeof(AssessmentFinding),
        typeof(Authorisation), typeof(AuthorisationStatusEvent), typeof(WalletOffer), typeof(WalletNonce), typeof(WalletAuthorization), typeof(WalletAccessToken), typeof(PresentationSession), typeof(Verifier), typeof(CrossBorderRequest), typeof(ScreeningHit), typeof(NotificationTemplate), typeof(CarrierPolicy), typeof(AdapterSettingChange), typeof(WorkflowConnectionChange), typeof(WorkflowActivityDefinition), typeof(RiskMatrixDefinition),
        typeof(PassengerBooking), typeof(AirlineEvent), typeof(MovementEvent),
        typeof(RetiredStatusIndex), typeof(CaseAttachment),
        typeof(WorkflowBlock), typeof(WorkflowLibraryItem), typeof(StaffRole), typeof(PermissionOverride), typeof(AccountAccess), typeof(IntegrationClient), typeof(PartnerCredential), typeof(CountrySettingsVersion),
        typeof(TripCheck), typeof(EntryRight), typeof(SeedHistory), typeof(CountryForm), typeof(StaffNotification), typeof(CountryLookup), typeof(CountryLookupItem),
    ];

    /// <summary>ADR-073: operator store: operator staff, payment ledger, settlement statements, shared content. No traveller data.</summary>
    private static readonly Type[] Operator =
    [
        typeof(AuditEvent), typeof(AuditChainHead), typeof(UserAccount), typeof(RefreshToken),
        typeof(OperatorPayment), typeof(OperatorPaymentEvent), typeof(OperatorLedgerEntry), typeof(OperatorStatement), typeof(SharedContentVersion),
    ];

    public static IReadOnlyList<Type> For(StoreKind store) => store switch
    {
        StoreKind.Operator => Operator,
        StoreKind.Home => Home,
        StoreKind.Vault => Vault,
        StoreKind.Node => Node,
        _ => throw new ArgumentOutOfRangeException(nameof(store), store, null),
    };
}
