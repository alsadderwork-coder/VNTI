using Vnti.Core.Services.Security;

namespace Vnti.Core.Services.Messaging;

/// <summary>
/// Which permission each message type needs when another member country sends it (ADR-047). A type that is in neither list
/// is refused, and a unit test fails when a new message type is added without a decision here.
/// </summary>
public static class ExchangeRules
{
    private static readonly Dictionary<string, string> Permission = new(StringComparer.Ordinal)
    {
        [MessageTypes.SubmissionPackage] = Permissions.ExchangeApplications,
        [MessageTypes.ApplicantResponse] = Permissions.ExchangeApplications,
        [MessageTypes.Withdraw] = Permissions.ExchangeApplications,
        [MessageTypes.Reinstate] = Permissions.ExchangeApplications,
        [MessageTypes.ReconsiderationRequest] = Permissions.ExchangeApplications,
        [MessageTypes.StatusChanged] = Permissions.ExchangeStatus,
        [MessageTypes.FirstEntryRecorded] = Permissions.ExchangeStatus,
        [MessageTypes.CardIssuanceRequested] = Permissions.ExchangeCards,
        [MessageTypes.DocumentChanged] = Permissions.ExchangeAuthorisations,
        [MessageTypes.RelinkRequest] = Permissions.ExchangeAuthorisations,
        [MessageTypes.EmployerChanged] = Permissions.ExchangeAuthorisations,
        [MessageTypes.WalletReset] = Permissions.ExchangeAuthorisations,
        [MessageTypes.CountryRequest] = Permissions.ExchangeDataRequests,
        [MessageTypes.CountryRequestAcknowledged] = Permissions.ExchangeDataRequests,
        [MessageTypes.CountryRequestClarification] = Permissions.ExchangeDataRequests,
        [MessageTypes.CountryRequestClarified] = Permissions.ExchangeDataRequests,
        [MessageTypes.CountryRequestWithdrawn] = Permissions.ExchangeDataRequests,
        [MessageTypes.DataAccessResponse] = Permissions.ExchangeDataRequests,
        [MessageTypes.TripDeclared] = Permissions.ExchangeTrips,
        [MessageTypes.TripCancelled] = Permissions.ExchangeTrips,
        [MessageTypes.TripCheckResult] = Permissions.ExchangeTrips,
        [MessageTypes.EntryRightRequested] = Permissions.ExchangeTrips,
        [MessageTypes.EntryRightStatus] = Permissions.ExchangeTrips,
        [MessageTypes.IssuerConsultationRequest] = Permissions.ExchangeTrips,
        [MessageTypes.IssuerConsultationResult] = Permissions.ExchangeTrips,
        [MessageTypes.ProductPublished] = Permissions.ExchangeCatalogue,
        [MessageTypes.CarrierPolicyPublished] = Permissions.ExchangeCatalogue,
        [MessageTypes.CountryProfile] = Permissions.ExchangeCatalogue,
        [MessageTypes.DisclosureNotice] = Permissions.ExchangeDisclosures,
    };

    /// <summary>Types that never cross a border: handled in the same process, or between a country's own node and home service.</summary>
    public static readonly IReadOnlySet<string> InsideOneCountry = new HashSet<string>(StringComparer.Ordinal)
    {
        MessageTypes.WorkflowAdvance,
        MessageTypes.BorderWriteBack,
        MessageTypes.NationalAuthorisationSync,
        MessageTypes.EntryRightApply,
        MessageTypes.NotifyTraveller,
        MessageTypes.CountryGrantChanged,
        MessageTypes.PeerTokenRequest,
        MessageTypes.TrustStoreChanged,
    };

    /// <summary>The permission another country needs to send this type, or null when no grant covers it.</summary>
    public static string? PermissionFor(string messageType) => Permission.GetValueOrDefault(messageType);
}
