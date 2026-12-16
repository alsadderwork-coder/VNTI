using Vnti.Core.Domain.Common;

namespace Vnti.Core.Services.Security;

/// <summary>
/// Immutable per-request context (SRS 9.6, ADR-003). Built once from the validated token of this
/// deployment's own issuer; never from a header, query parameter or request body.
/// </summary>
public sealed class CountryContext
{
    public CountryCode Country { get; }
    public string SubjectId { get; }
    public string? Role { get; }
    public IReadOnlySet<string> Permissions { get; }

    public CountryContext(CountryCode country, string subjectId, string? role, IEnumerable<string> permissions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subjectId);
        Country = country;
        SubjectId = subjectId;
        Role = role;
        Permissions = permissions.ToHashSet(StringComparer.Ordinal);
    }

    public bool HasPermission(string permission) => Permissions.Contains(permission);
}

public interface ICountryContextAccessor
{
    /// <summary>The context of the current request, or null before authentication has completed.</summary>
    CountryContext? Current { get; }

    CountryContext Required => Current ?? throw new InvalidOperationException("No country context for this request.");
}
