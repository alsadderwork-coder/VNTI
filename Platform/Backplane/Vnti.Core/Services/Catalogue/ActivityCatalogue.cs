using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vnti.Core.Services.Catalogue;

/// <summary>
/// One activity of a country's catalogue (OP item 28, after AMAN's activity catalogue). Operational activities are
/// the built-in ones: their behaviour is code, keyed by code. A country adds HTTP, Notification, Document and
/// Additional information activities; each is versioned, a second approver publishes it, and a product version
/// copies the published configuration in when it is submitted, so a later version never changes an approved product.
/// </summary>
public sealed record ActivityDefinitionBody(
    string Category,
    LocalisedText Name,
    LocalisedText? Description,
    string? Icon,
    string? Colour,
    IReadOnlyList<string> AppliesTo,
    bool AutoProcess,
    HttpStepConfig? Http = null,
    NotificationStepConfig? Notification = null,
    InformationStepConfig? Request = null);

/// <summary>An entry as the Activities page and the designer palette show it.</summary>
public sealed record ActivityCatalogueEntry(string Code, int Version, string Category, LocalisedText Name, LocalisedText? Description, string? Icon, string? Colour, IReadOnlyList<string> AppliesTo, bool AutoProcess, bool BuiltIn, bool Waits);

public static partial class ActivityCatalogue
{
    public const string Operational = "operational";
    public const string Http = "http";
    public const string Notification = "notification";
    public const string Document = "document";
    public const string AdditionalInformation = "additionalInformation";

    public static readonly IReadOnlyList<string> Categories = [Operational, Http, Notification, Document, AdditionalInformation];

    /// <summary>
    /// Categories a country may add; operational activities are built in. Document is no longer offered (Ahmad 21 Dec
    /// 2026, ADR-071): the officer asks for documents from a claimed case; versions published before still run.
    /// </summary>
    public static readonly IReadOnlyList<string> CountryCategories = [Http, Notification, AdditionalInformation];

    public const string Application = "application";
    public const string Trip = "trip";
    public static readonly IReadOnlyList<string> Scopes = [Application, Trip];

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,39}$")]
    private static partial Regex CodePattern();

    /// <summary>Catalogue codes are upper case (SCREAMING_SNAKE, as in AMAN); built-in activity codes are camelCase.</summary>
    public static bool IsCatalogueCode(string? code) => code is not null && CodePattern().IsMatch(code);

    /// <summary>The built-in activities, registered as Operational entries of every country's catalogue.</summary>
    public static IReadOnlyList<ActivityCatalogueEntry> BuiltIns() => WorkflowCatalogue.Activities
        .Select(a => new ActivityCatalogueEntry(a.Code, 1, Operational, a.Name, a.Description, null, null,
            WorkflowActivities.ForbiddenOnTrip(a.Code) ? [Application] : a.Code == WorkflowActivities.ConsultIssuer ? [Trip] : [Application, Trip],
            !a.Waits, BuiltIn: true, a.Waits))
        .ToList();

    public static ActivityDefinitionBody Parse(string json) => JsonSerializer.Deserialize<ActivityDefinitionBody>(json, Json) ?? throw new JsonException("empty activity definition");

    public static string ToJson(ActivityDefinitionBody body) => JsonSerializer.Serialize(body, Json);

    public static IReadOnlyList<string> Validate(string code, ActivityDefinitionBody body)
    {
        var problems = new List<string>();
        if (!IsCatalogueCode(code))
        {
            problems.Add("the code is 2 to 40 upper-case letters, digits or underscores, starting with a letter");
        }

        if (!CountryCategories.Contains(body.Category))
        {
            problems.Add(body.Category == Document
                ? "the category document is no longer offered: the officer asks for documents from the case (Request information)"
                : $"the category must be one of {string.Join(", ", CountryCategories)}; operational activities are built in");
        }

        if (string.IsNullOrWhiteSpace(body.Name?.En) || string.IsNullOrWhiteSpace(body.Name?.Ar) || body.Name.En.Length > 100 || body.Name.Ar.Length > 100)
        {
            problems.Add("the name is required in English and Arabic, at most 100 characters each");
        }

        if (body.Description is { } d && (d.En?.Length > 500 || d.Ar?.Length > 500))
        {
            problems.Add("the description is at most 500 characters per language");
        }

        // Ahmad 21 Dec 2026: activities carry no icon or colour; values in versions stored before are ignored.
        if (body.AppliesTo is not { Count: > 0 } || body.AppliesTo.Any(s => !Scopes.Contains(s)) || body.AppliesTo.Distinct().Count() != body.AppliesTo.Count)
        {
            problems.Add("applies to the application, a trip or both");
        }

        switch (body.Category)
        {
            case Http:
                if (body.Http is null || string.IsNullOrWhiteSpace(body.Http.Connection))
                {
                    problems.Add("an HTTP activity names a connection, a method and a path; never an address or a secret");
                }
                else
                {
                    var probe = new WorkflowDefinition([new WorkflowStep("probe", StepTypes.Http, "end", Http: body.Http), new WorkflowStep("end", StepTypes.End)]);
                    problems.AddRange(probe.Issues().Where(i => i.StepId == "probe").Select(i => i.Message.Replace("step 'probe': ", string.Empty, StringComparison.Ordinal)));

                    // A GET sends no body (the runtime sends fields only with POST or PUT), so fields on a GET would silently go nowhere.
                    if (body.Http.Method == "GET" && body.Http.Body is { Count: > 0 })
                    {
                        problems.Add("a GET sends no fields: choose POST or PUT to send them");
                    }

                    if ((body.Http.Body ?? []).Select(f => f.Name).Concat((body.Http.Outputs ?? []).Select(o => $"out:{o.Name}")).GroupBy(n => n, StringComparer.Ordinal).Any(g => g.Count() > 1))
                    {
                        problems.Add("each field sent and each value read back has its own name");
                    }
                }

                break;
            case Notification:
                if (body.Notification is null)
                {
                    problems.Add($"a notification has a message of 1 to {NotificationStepConfig.MaxLength} characters");
                }
                else
                {
                    problems.AddRange(body.Notification.Problems());
                }

                break;
            case Document:
                if (body.Request is null || body.Request.Documents is not { Count: > 0 })
                {
                    problems.Add("a document activity names at least one document");
                }
                else
                {
                    problems.AddRange(body.Request.Problems());
                }

                break;
            case AdditionalInformation:
                // ADR-071: the questions are a form of the country's library (Workflow > Forms); the question is its introduction.
                if (body.Request is null || string.IsNullOrWhiteSpace(body.Request.FormCode))
                {
                    problems.Add("an additional information activity names a form of Workflow > Forms");
                }
                else
                {
                    problems.AddRange(body.Request.Problems());
                    if (!IsCatalogueCode(body.Request.FormCode.ToUpperInvariant().Replace('-', '_')))
                    {
                        problems.Add("the form code is letters, digits, hyphens or underscores");
                    }

                    if (body.Request.Documents is { Count: > 0 })
                    {
                        problems.Add("an additional information activity asks a form, not documents");
                    }
                }

                break;
        }

        return problems;
    }

    public static bool Waits(ActivityDefinitionBody body) => body.Category is Document or AdditionalInformation;

    public static ActivityCatalogueEntry Entry(string code, int version, ActivityDefinitionBody body) =>
        new(code, version, body.Category, body.Name, body.Description, null, null, body.AppliesTo, body.AutoProcess, BuiltIn: false, Waits(body));

    /// <summary>The concrete step a catalogue activity becomes, keeping the referring step's id, name and link.</summary>
    public static WorkflowStep ToStep(WorkflowStep reference, ActivityDefinitionBody body)
    {
        var name = reference.Name ?? body.Name.En;
        return body.Category switch
        {
            Http => new WorkflowStep(reference.Id, StepTypes.Http, reference.Next, Name: name, Description: reference.Description, Http: body.Http),
            Notification => new WorkflowStep(reference.Id, StepTypes.Notification, reference.Next, Name: name, Description: reference.Description, Notification: body.Notification),
            _ => new WorkflowStep(reference.Id, StepTypes.Activity, reference.Next, Activity: WorkflowActivities.RequestInformation, Name: name, Description: reference.Description, Request: body.Request),
        };
    }

    /// <summary>
    /// Replaces every step that names a catalogue activity with its published configuration. <paramref name="resolve"/>
    /// returns the published body of a code (a version, or the latest when null), or null when there is none.
    /// </summary>
    public static (WorkflowDefinition Workflow, IReadOnlyList<string> Problems) Expand(WorkflowDefinition workflow, Func<string, int?, ActivityDefinitionBody?> resolve)
    {
        var problems = new List<string>();
        if (!workflow.Steps.Any(s => s.Type == StepTypes.Activity && IsCatalogueCode(s.Activity)))
        {
            return (workflow, problems);
        }

        // ADR-071 (O42): "applies to" is enforced; an activity runs only on the path(s) it was published for.
        var tripPath = workflow.TripPath();
        var applicationPath = workflow.ApplicationPath();
        var steps = new List<WorkflowStep>();
        foreach (var step in workflow.Steps)
        {
            if (step.Type != StepTypes.Activity || !IsCatalogueCode(step.Activity))
            {
                steps.Add(step);
                continue;
            }

            if (resolve(step.Activity!, step.ActivityVersion) is not { } body)
            {
                problems.Add($"step '{step.Id}': activity '{step.Activity}'{(step.ActivityVersion is { } v ? $" version {v}" : string.Empty)} is not published");
                steps.Add(step);
                continue;
            }

            if (tripPath.Contains(step.Id) && !body.AppliesTo.Contains(Trip))
            {
                problems.Add($"step '{step.Id}': activity '{step.Activity}' is not published for trips but is on the trip path");
            }

            if (applicationPath.Contains(step.Id) && !body.AppliesTo.Contains(Application))
            {
                problems.Add($"step '{step.Id}': activity '{step.Activity}' is published for trips only but is on the application path");
            }

            steps.Add(ToStep(step, body));
        }

        return (workflow with { Steps = steps }, problems);
    }
}
