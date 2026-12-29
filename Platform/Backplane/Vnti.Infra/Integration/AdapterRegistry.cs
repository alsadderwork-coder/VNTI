using Vnti.Core.Services.Providers;

namespace Vnti.Infra.Integration;

/// <summary>
/// The adapter declarations of one deployment (FR-INT-003). The pilot declares its simulators; a real
/// deployment replaces the list from configuration ("Integrations:Adapters") when it contracts a
/// provider. HTTP timeouts of the outbound adapters come from here, so the declaration is what runs.
/// </summary>
public sealed class AdapterRegistry
{
    public const string Screening = AdapterIds.Screening;
    public const string Sltd = AdapterIds.Sltd;
    public const string Kyc = AdapterIds.Kyc;
    public const string Financial = AdapterIds.Financial;
    public const string Notification = AdapterIds.Notification;
    public const string Payment = AdapterIds.Payment;
    public const string MovementFeeds = AdapterIds.MovementFeeds;
    public const string BorderSystem = AdapterIds.BorderSystem;
    public const string NationalAuthorisation = AdapterIds.NationalAuthorisation;
    public const string IdentitySession = AdapterIds.IdentitySession;
    public const string CardPrint = AdapterIds.CardPrint;
    public const string ResidencePermits = AdapterIds.ResidencePermits;

    /// <summary>Outbound adapters whose calls are counted for integration health (FR-INT-007).</summary>
    public static readonly IReadOnlyList<string> Monitored = [Screening, Sltd, Kyc, Financial, Notification, Payment, BorderSystem, NationalAuthorisation, IdentitySession, CardPrint, ResidencePermits];

    public AdapterRegistry(IEnumerable<AdapterDeclaration> configured, string deployment)
    {
        var list = configured.ToList();
        Declarations = (list.Count > 0 ? list : PilotDefaults()).Where(d => d.Availability.Contains(deployment, StringComparer.OrdinalIgnoreCase) || d.Availability.Contains("*")).ToList();
        var problems = Declarations.SelectMany(d => d.Validate()).ToList();
        if (problems.Count > 0)
        {
            throw new InvalidOperationException($"Invalid adapter declarations: {string.Join("; ", problems)}");
        }
    }

    public IReadOnlyList<AdapterDeclaration> Declarations { get; }

    public TimeSpan TimeoutFor(string id) =>
        TimeSpan.FromSeconds(Declarations.FirstOrDefault(d => d.Id == id)?.TimeoutSeconds ?? 10);

    private const string NoRetry = "none: an unavailable answer is recorded as unavailable (never as clear) and an officer decides";
    private const string Simulated = "simulator: synthetic data only, held in memory, cleared on restart";

    public static List<AdapterDeclaration> PilotDefaults() =>
    [
        new()
        {
            Id = Screening, Name = "Security screening (simulated official and commercial lists)", Categories = [AdapterCategories.Screening], Direction = "outbound",
            Operations = ["screen-person"], DataCategories = ["name", "date-of-birth", "nationality", "document-number"], Availability = ["*"],
            Authentication = "service network only (pilot); mTLS or OAuth client credentials in production", TimeoutSeconds = 10, RetryPolicy = NoRetry + "; re-screening job runs on the product's schedule",
            Retention = Simulated, ProcessingLocations = ["destination country"], StorageLocations = ["destination country"],
        },
        new()
        {
            Id = Sltd, Name = "Lost and stolen documents through the national central bureau (simulated)", Categories = [AdapterCategories.Screening, AdapterCategories.DocumentVerification], Direction = "outbound",
            Operations = ["check-document"], DataCategories = ["document-number", "issuing-country", "document-type"], Availability = ["*"],
            Authentication = "service network only (pilot); national central bureau credentials in production", TimeoutSeconds = 10, RetryPolicy = NoRetry,
            Retention = Simulated, ProcessingLocations = ["destination country"], StorageLocations = ["destination country"],
        },
        new()
        {
            Id = Kyc, Name = "Identity verification: document, chip, liveness, face match (simulated; the Android app uses the country's real provider when configured, ADR-075)", Categories = [AdapterCategories.Kyc, AdapterCategories.Biometric, AdapterCategories.DocumentVerification], Direction = "outbound",
            Operations = ["verify-identity", "link-previous-passport"], DataCategories = ["document-data", "face-image-reference", "chip-data", "previous-document-number"], Availability = ["home"],
            Authentication = "service network only (pilot); provider API key or mTLS in production", TimeoutSeconds = 20, RetryPolicy = "none: the traveller retries the step",
            Retention = "per provider registration (Providers:Kyc), 7 to 30 days in the pilot", ProcessingLocations = ["EU", "TT"], StorageLocations = ["EU", "TT"],
        },
        new()
        {
            Id = Financial, Name = "Financial document intelligence and open banking (simulated)", Categories = [AdapterCategories.Financial], Direction = "outbound",
            Operations = ["analyse-document", "fetch-account-summary"], DataCategories = ["bank-statement", "account-balances", "income"], Availability = ["home"],
            Authentication = "service network only (pilot); provider credentials and traveller consent token in production", TimeoutSeconds = 30, RetryPolicy = "none: the traveller uploads again",
            Retention = "provider deletes after analysis; the vault keeps the document until the traveller deletes it", ProcessingLocations = ["home hosting country"], StorageLocations = ["home hosting country"],
        },
        new()
        {
            Id = Notification, Name = "E-mail delivery (simulated mailbox)", Categories = [AdapterCategories.Notification], Direction = "outbound",
            Operations = ["send-email"], DataCategories = ["email-address", "notification-text"], Availability = ["*"],
            Authentication = "service network only (pilot); provider API key in production", TimeoutSeconds = 10, RetryPolicy = "outbox retry with exponential backoff, then parked for operations",
            Retention = Simulated, ProcessingLocations = ["deployment country"], StorageLocations = ["deployment country"],
        },
        new()
        {
            Id = Payment, Name = "Hosted checkout and disputes (simulated)", Categories = [AdapterCategories.Payment], Direction = "outbound",
            Operations = ["create-checkout", "webhook: checkout and dispute events"], DataCategories = ["amount", "currency", "order-reference"], Availability = ["*"],
            Authentication = "outbound: service network only (pilot); inbound webhooks: HMAC-SHA256 signature with a 5 minute tolerance", TimeoutSeconds = 10, RetryPolicy = "provider retries webhooks; each event is applied once by its id",
            Retention = Simulated + "; no card data reaches VNTI", ProcessingLocations = ["destination country"], StorageLocations = ["destination country"],
        },
        new()
        {
            Id = MovementFeeds, Name = "Border crossings, airline events and bookings (API/PNR, simulated)", Categories = [AdapterCategories.ApiPnr, AdapterCategories.BorderSystem], Direction = "inbound",
            Operations = ["border-event", "airline-event", "booking"], DataCategories = ["document-number", "flight", "crossing time and place"], Availability = ["*"],
            Authentication = "HMAC-SHA256 signature per feed", TimeoutSeconds = 10, RetryPolicy = "sender retries; events are idempotent by source event id",
            Retention = "always kept, unless the deployment sets Retention:MovementDays (ADR-089)", ProcessingLocations = ["destination country"], StorageLocations = ["destination country"],
        },
        new()
        {
            Id = BorderSystem, Name = "National border system write-back of authorisations (simulated)", Categories = [AdapterCategories.BorderSystem], Direction = "outbound",
            Operations = ["publish-authorisation: issue, status change, re-link, stay extension"], DataCategories = ["authorisation-number", "status", "validity", "document-number", "nationality"], Availability = ["*"],
            Authentication = "service network only (pilot); mTLS to the national border system in production", TimeoutSeconds = 10,
            RetryPolicy = "attempted at once; on failure the node retries with exponential backoff up to 6 hours, and the case shows the write-back as failing",
            Retention = Simulated + "; the border system keeps the latest revision per authorisation", ProcessingLocations = ["destination country"], StorageLocations = ["destination country"],
        },
        new()
        {
            Id = NationalAuthorisation, Name = "National ETA or eVisa system: registration of linked authorisations (simulated)", Categories = [AdapterCategories.NationalAuthorisation], Direction = "outbound",
            Operations = ["register-authorisation: issue, status change, re-link", "callback: national revocation (HMAC-signed)"], DataCategories = ["authorisation-number", "status", "validity", "document-number", "nationality"], Availability = ["*"],
            Authentication = "outbound: service network only (pilot), mTLS in production; inbound callback: HMAC-SHA256 signature with a 5 minute tolerance", TimeoutSeconds = 10,
            RetryPolicy = "attempted at once; on failure the node retries with exponential backoff up to 6 hours, and verification answers pending-national until registered",
            Retention = Simulated + "; the national system keeps the latest revision per authorisation", ProcessingLocations = ["destination country"], StorageLocations = ["destination country"],
        },
        new()
        {
            Id = IdentitySession, Name = "Destination identity verification sessions for first-time visitors (simulated, ADR-034)", Categories = [AdapterCategories.Kyc, AdapterCategories.Biometric], Direction = "outbound",
            Operations = ["start-session: document and name for one application", "callback: session outcomes (HMAC-signed)"], DataCategories = ["document-number", "names", "date-of-birth", "nationality", "outcomes"], Availability = ["*"],
            Authentication = "outbound: service network only (pilot), mTLS in production; inbound callback: HMAC-SHA256 signature with a 5 minute tolerance", TimeoutSeconds = 10,
            RetryPolicy = "attempted when the workflow reaches the step; on failure the activity records unavailable and an officer decides",
            Retention = Simulated + "; images and chip data stay with the provider, VNTI keeps outcomes only", ProcessingLocations = ["destination country"], StorageLocations = ["destination country"],
        },
        new()
        {
            Id = CardPrint, Name = "Card print bureau of the home country: physical pre-clearance cards (simulated, ADR-035)", Categories = [AdapterCategories.CardProduction], Direction = "outbound",
            Operations = ["submit-order: the printed content of one card version", "order-status: printed, dispatched, delivered or failed (polled)"], DataCategories = ["card-number", "names", "date-of-birth", "nationality", "document-number", "destinations", "validity"], Availability = ["*"],
            Authentication = "outbound: service network only (pilot), mTLS in production", TimeoutSeconds = 10,
            RetryPolicy = "submitted when the card is issued or reprinted; a failed submission stays Requested and the home job retries; status is polled by the home job and on the traveller's card page",
            Retention = Simulated + "; the bureau keeps orders for its production and delivery records", ProcessingLocations = ["home country"], StorageLocations = ["home country"],
        },
        new()
        {
            Id = ResidencePermits, Name = "Residence permit register of this country: checks a permit a resident declares (simulated, ADR-061)", Categories = [AdapterCategories.Kyc], Direction = "outbound",
            Operations = ["check: permit number, nationality, date of birth and surname; answers valid, expired, not found, mismatch or revoked with the expiry"], DataCategories = ["permit-number", "surname", "date-of-birth", "nationality"], Availability = ["*"],
            Authentication = "outbound: service network only (pilot), mTLS in production", TimeoutSeconds = 10,
            RetryPolicy = "called when the traveller saves the declaration; on failure nothing is stored and the traveller is asked to try again",
            Retention = Simulated + "; the home service keeps the result, the expiry and the encrypted permit number", ProcessingLocations = ["home country"], StorageLocations = ["home country"],
        },
    ];
}
