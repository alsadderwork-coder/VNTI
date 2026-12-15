namespace Vnti.Core.Services.Providers;

/// <summary>Integration categories of FR-INT-002.</summary>
public static class AdapterCategories
{
    public const string ApiPnr = "api-pnr";
    public const string Kyc = "kyc";
    public const string Biometric = "biometric";
    public const string DocumentVerification = "document-verification";
    public const string Financial = "financial";
    public const string Screening = "screening";
    public const string Payment = "payment";
    public const string Notification = "notification";
    public const string BorderSystem = "border-system";
    public const string NationalAuthorisation = "national-authorisation";

    /// <summary>ADR-035: production of physical cards by the home country's print bureau.</summary>
    public const string CardProduction = "card-production";

    public static readonly IReadOnlyList<string> All = [ApiPnr, Kyc, Biometric, DocumentVerification, Financial, Screening, Payment, Notification, BorderSystem, NationalAuthorisation, CardProduction];
}

/// <summary>
/// What an integration adapter does and on which terms (FR-INT-003, FR-KYC-007): operations, data
/// categories, where it is available, how it authenticates, its timeout and retry policy, what it may
/// retain and where it processes and stores data. Published to staff so each country can check it.
/// </summary>
public sealed record AdapterDeclaration
{
    public const int MaxTimeoutSeconds = 120;

    public required string Id { get; init; }
    public required string Name { get; init; }
    public required IReadOnlyList<string> Categories { get; init; }

    /// <summary>"outbound" when VNTI calls the provider; "inbound" when the provider calls VNTI.</summary>
    public required string Direction { get; init; }
    public required IReadOnlyList<string> Operations { get; init; }
    public required IReadOnlyList<string> DataCategories { get; init; }

    /// <summary>Deployments where the adapter is used: "home" or a country code.</summary>
    public required IReadOnlyList<string> Availability { get; init; }
    public required string Authentication { get; init; }
    public required int TimeoutSeconds { get; init; }
    public required string RetryPolicy { get; init; }
    public required string Retention { get; init; }
    public required IReadOnlyList<string> ProcessingLocations { get; init; }
    public required IReadOnlyList<string> StorageLocations { get; init; }

    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(Name))
        {
            problems.Add("id and name are required");
        }

        problems.AddRange(Categories.Where(c => !AdapterCategories.All.Contains(c)).Select(c => $"{Id}: unknown category '{c}'"));
        if (Categories.Count == 0 || Operations.Count == 0 || DataCategories.Count == 0 || Availability.Count == 0)
        {
            problems.Add($"{Id}: categories, operations, data categories and availability are required");
        }

        if (Direction is not ("outbound" or "inbound"))
        {
            problems.Add($"{Id}: direction must be outbound or inbound");
        }

        if (TimeoutSeconds is < 1 or > MaxTimeoutSeconds)
        {
            problems.Add($"{Id}: timeout must be between 1 and 120 seconds");
        }

        if (string.IsNullOrWhiteSpace(Authentication) || string.IsNullOrWhiteSpace(RetryPolicy) || string.IsNullOrWhiteSpace(Retention))
        {
            problems.Add($"{Id}: authentication, retry policy and retention are required");
        }

        if (ProcessingLocations.Count == 0 || StorageLocations.Count == 0)
        {
            problems.Add($"{Id}: processing and storage locations are required (FR-KYC-007)");
        }

        return problems;
    }
}
