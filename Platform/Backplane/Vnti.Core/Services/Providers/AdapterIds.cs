namespace Vnti.Core.Services.Providers;

/// <summary>Ids of the adapters to outside systems (FR-INT-003), shared by the deployments and the Business hosts (ADR-044).</summary>
public static class AdapterIds
{
    public const string Screening = "screening";
    public const string Sltd = "sltd";
    public const string Kyc = "kyc";
    public const string Financial = "financial";
    public const string Notification = "notification";
    public const string Payment = "payment";
    public const string MovementFeeds = "movement-feeds";
    public const string BorderSystem = "border-system";
    public const string NationalAuthorisation = "national-authorisation";
    public const string IdentitySession = "identity-session";
    public const string CardPrint = "card-print";
    public const string ResidencePermits = "residence-permits";
}
