namespace Vnti.Core.Services.Security;

/// <summary>Permission catalogue. Names are stable API.</summary>
public static class Permissions
{
    public const string AuditRead = "audit.read";

    /// <summary>Manage staff accounts of the same deployment (FR-ADM-001, FR-ADM-002). Not traveller accounts.</summary>
    public const string UsersManage = "users.manage";

    // Traveller (home)
    public const string ProfileSelf = "profile.self";

    // Platform staff (home)
    public const string PlatformStaff = "platform.staff";
    public const string DuplicateReview = "dedup.review";
    public const string TrustStoreManage = "trust-store.manage";
    public const string DataRequestsDecide = "data-requests.decide";

    // Officers (node)
    public const string ApplicationsRead = "applications.read";
    public const string ApplicationsDecide = "applications.decide";
    public const string AuthorisationsManage = "authorisations.manage";
    public const string ProductsManage = "products.manage";
    public const string VerifiersManage = "verifiers.manage";
    public const string NotificationsManage = "notifications.manage";
    public const string PaymentsRefund = "payments.refund";
    public const string ReportsRead = "reports.read";
    public const string CrossBorderRequest = "cross-border.request";
    public const string CrossBorderDecide = "cross-border.decide";

    /// <summary>Propose and approve adapter settings (FR-ADM-001); dual control needs two holders.</summary>
    public const string IntegrationsManage = "integrations.manage";

    /// <summary>Issue, refuse and revoke home-country attestations for this country's citizens (ADR-028).</summary>
    public const string HomeAttestationDecide = "home-attestation.decide";

    // Relying parties (node)
    public const string VerifyAuthorisation = "authorisations.verify";
}

/// <summary>Roles and the permissions they carry. A role belongs to one kind of account.</summary>
public static class Roles
{
    public const string Traveller = "traveller";
    public const string PlatformReviewer = "platform-reviewer";
    public const string PlatformAdmin = "platform-admin";
    public const string Officer = "officer";
    public const string Supervisor = "supervisor";
    public const string CountryAdmin = "country-admin";
    public const string Verifier = "verifier";

    private static readonly Dictionary<string, string[]> Grants = new(StringComparer.Ordinal)
    {
        [Traveller] = [Permissions.ProfileSelf],
        [PlatformReviewer] = [Permissions.PlatformStaff, Permissions.DuplicateReview, Permissions.DataRequestsDecide, Permissions.AuditRead],
        [PlatformAdmin] = [Permissions.PlatformStaff, Permissions.TrustStoreManage, Permissions.UsersManage, Permissions.AuditRead],
        [Officer] = [Permissions.ApplicationsRead, Permissions.ApplicationsDecide, Permissions.CrossBorderRequest],
        [Supervisor] =
        [
            Permissions.ApplicationsRead, Permissions.ApplicationsDecide, Permissions.AuthorisationsManage, Permissions.PaymentsRefund,
            Permissions.ProductsManage, Permissions.VerifiersManage, Permissions.NotificationsManage, Permissions.AuditRead, Permissions.ReportsRead,
            Permissions.CrossBorderRequest, Permissions.CrossBorderDecide, Permissions.IntegrationsManage, Permissions.HomeAttestationDecide,
        ],
        // Administers the country deployment without reading case content (FR-ADM-001).
        [CountryAdmin] = [Permissions.UsersManage, Permissions.ProductsManage, Permissions.VerifiersManage, Permissions.NotificationsManage, Permissions.AuditRead, Permissions.ReportsRead, Permissions.IntegrationsManage],
        [Verifier] = [Permissions.VerifyAuthorisation],
    };

    /// <summary>Roles a staff administrator may assign in a deployment of this kind.</summary>
    public static IReadOnlyList<string> StaffRolesFor(bool platform) =>
        platform ? [PlatformReviewer, PlatformAdmin] : [Officer, Supervisor, CountryAdmin];

    /// <summary>The administrator role of a deployment; at least one active holder must remain.</summary>
    public static string AdminRoleFor(bool platform) => platform ? PlatformAdmin : CountryAdmin;

    public static IReadOnlyList<string> PermissionsOf(string role) =>
        Grants.TryGetValue(role, out var permissions) ? permissions : [];

    public static bool Exists(string role) => Grants.ContainsKey(role);
}

/// <summary>Claim names in VNTI access tokens (ADR-020).</summary>
public static class VntiClaims
{
    public const string Country = "ctry";
    public const string Role = "role";
    public const string Permission = "perm";
    public const string ClaimSet = "claimset";
}
