using System.Text.Json;

namespace Vnti.Wallet.App.Services;

/// <summary>
/// What the traveller chose and answered in the application before it is sent (ADR-063, ADR-079). It is kept encrypted on
/// this phone only, so the app can be closed in between, and goes when the application is sent or the session ends.
/// </summary>
/// <param name="Answers">By service ("JM:CODE") or <see cref="Home"/>, each a question or form field and its value.</param>
/// <param name="Employer">An employer typed before going back, when it was not complete enough for the profile.</param>
/// <param name="Contact">An address and phone typed before going back, in the same way.</param>
internal sealed record FlowDraft(IReadOnlyList<string> Countries, Dictionary<string, Dictionary<string, string>> Answers, EmployerDetails? Employer = null, ContactDetails? Contact = null)
{
    /// <summary>The group of the home country's own questions.</summary>
    public const string Home = "home";
    private const string Key = "vnti.application-draft";

    public static FlowDraft Empty { get; } = new([], []);

    /// <summary>ADR-083: the countries and answers of an application that was not paid yet, to change them. Sealed answers do not come back and are typed again.</summary>
    public static FlowDraft Of(SubmissionView draft) => new(
        [.. draft.Applications.Where(a => a.Role != "HomeApproval").Select(a => a.Destination).Distinct()],
        draft.Applications.Where(a => a.Answers is { Count: > 0 }).GroupBy(a => a.Role == "HomeApproval" ? Home : $"{a.Destination}:{a.ProductCode}").ToDictionary(g => g.Key, g => g.First().Answers!));

    public static string KeyOf(CatalogueItem item) => $"{item.Destination}:{item.ProductCode}";

    public FlowDraft With(IEnumerable<KeyValuePair<string, Dictionary<string, string>>> answers)
    {
        var all = new Dictionary<string, Dictionary<string, string>>(Answers);
        foreach (var (group, values) in answers)
        {
            all[group] = values;
        }

        return this with { Answers = all };
    }

    public static async Task<FlowDraft> ReadAsync()
    {
        try
        {
            return await SecureStorage.Default.GetAsync(Key) is { } saved && JsonSerializer.Deserialize<FlowDraft>(saved) is { Countries: not null, Answers: not null } draft ? draft : Empty;
        }
        catch (JsonException)
        {
            // Written by another version of the app: start the choices again.
            return Empty;
        }
    }

    public Task SaveAsync() => SecureStorage.Default.SetAsync(Key, JsonSerializer.Serialize(this));

    public static void Forget() => SecureStorage.Default.Remove(Key);
}
