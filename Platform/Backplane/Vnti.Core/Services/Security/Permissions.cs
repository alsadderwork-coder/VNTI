namespace Vnti.Core.Services.Security;

/// <summary>Permission catalogue. Names are stable API.</summary>
public static class Permissions
{
    public const string AuditRead = "audit.read";

    // Traveller (hub)
    public const string ProfileSelf = "profile.self";

    // Platform staff (hub)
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
    public const string ReportsRead = "reports.read";
    public const string CrossBorderRequest = "cross-border.request";
    public const string CrossBorderDecide = "cross-border.decide";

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
    public const string Verifier = "verifier";

    private static readonly Dictionary<string, string[]> Grants = new(StringComparer.Ordinal)
    {
        [Traveller] = [Permissions.ProfileSelf],
        [PlatformReviewer] = [Permissions.PlatformStaff, Permissions.DuplicateReview, Permissions.DataRequestsDecide, Permissions.AuditRead],
        [PlatformAdmin] = [Permissions.PlatformStaff, Permissions.TrustStoreManage, Permissions.AuditRead],
        [Officer] = [Permissions.ApplicationsRead, Permissions.ApplicationsDecide, Permissions.CrossBorderRequest],
        [Supervisor] =
        [
            Permissions.ApplicationsRead, Permissions.ApplicationsDecide, Permissions.AuthorisationsManage,
            Permissions.ProductsManage, Permissions.VerifiersManage, Permissions.AuditRead, Permissions.ReportsRead,
            Permissions.CrossBorderRequest, Permissions.CrossBorderDecide,
        ],
        [Verifier] = [Permissions.VerifyAuthorisation],
    };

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
