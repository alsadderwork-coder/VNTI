namespace Vnti.Core.Services.Security;

/// <summary>Permission catalogue. Grows module by module; names are stable API.</summary>
public static class Permissions
{
    public const string AuditRead = "audit.read";
}

/// <summary>Claim names in VNTI access tokens (ADR-020).</summary>
public static class VntiClaims
{
    public const string Country = "ctry";
    public const string Role = "role";
    public const string Permission = "perm";
}
