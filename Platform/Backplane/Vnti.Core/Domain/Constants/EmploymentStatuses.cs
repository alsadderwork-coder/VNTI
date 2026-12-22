namespace Vnti.Core.Domain.Constants;

/// <summary>Ahmad 22 December 2026: the traveller's employment status in the profile's employer section.</summary>
public static class EmploymentStatuses
{
    public const string Employed = "employed";
    public const string SelfEmployed = "selfEmployed";

    /// <summary>A business owner or investor: not employed by others, but names the company.</summary>
    public const string Investor = "investor";

    public const string Unemployed = "unemployed";
    public const string Retired = "retired";
    public const string Student = "student";

    public static readonly IReadOnlyList<string> All = [Employed, SelfEmployed, Investor, Unemployed, Retired, Student];

    public static bool IsKnown(string? value) => value is not null && All.Contains(value);

    /// <summary>The statuses that name a company (employer, own business or the company invested in).</summary>
    public static bool NamesCompany(string? value) => value is null or Employed or SelfEmployed or Investor;

    /// <summary>Only an employee gives a role; the company of the self-employed or an investor is enough.</summary>
    public static bool NeedsRole(string? value) => value is null or Employed;
}
