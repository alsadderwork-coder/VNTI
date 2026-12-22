using System.Globalization;

namespace Vnti.Core.Services.Catalogue;

/// <summary>
/// One comparison in a condition (ADR-038 C5): a fact from the fact catalogue, an operator and a value.
/// A closed vocabulary: nothing is evaluated as code and there is no expression language.
/// </summary>
public sealed record ConditionRule(string Field, string Operator, string? Value = null, IReadOnlyList<string>? Values = null);

/// <summary>Rules and nested groups combined with <c>and</c> or <c>or</c>.</summary>
public sealed record ConditionGroup(string Combine = ConditionGroup.And, IReadOnlyList<ConditionRule>? Rules = null, IReadOnlyList<ConditionGroup>? Groups = null)
{
    public const string And = "and";
    public const string Or = "or";
    public const int MaxDepth = 4;
    public const int MaxRules = 30;

    public static ConditionGroup Of(params ConditionRule[] rules) => new(And, rules);

    public int RuleCount() => (Rules?.Count ?? 0) + (Groups?.Sum(g => g.RuleCount()) ?? 0);

    public int Depth() => 1 + (Groups is { Count: > 0 } ? Groups.Max(g => g.Depth()) : 0);

    public IEnumerable<ConditionRule> AllRules() => (Rules ?? []).Concat((Groups ?? []).SelectMany(g => g.AllRules()));
}

public static class ConditionOperators
{
    public const string EqualTo = "equals";
    public const string NotEqualTo = "notEquals";
    public const string In = "in";
    public const string NotIn = "notIn";
    public const string GreaterThan = "greaterThan";
    public const string LessThan = "lessThan";
    public const string GreaterOrEqual = "greaterOrEqual";
    public const string LessOrEqual = "lessOrEqual";
    public const string IsNull = "isNull";
    public const string IsNotNull = "isNotNull";
    public const string Contains = "contains";

    public static readonly IReadOnlyList<string> All = [EqualTo, NotEqualTo, In, NotIn, GreaterThan, LessThan, GreaterOrEqual, LessOrEqual, IsNull, IsNotNull, Contains];

    /// <summary>Operators that make sense for a fact type; the designer offers only these.</summary>
    public static IReadOnlyList<string> For(string factType) => factType switch
    {
        FactTypes.Boolean => [EqualTo, NotEqualTo, IsNull, IsNotNull],
        FactTypes.Number => [EqualTo, NotEqualTo, GreaterThan, LessThan, GreaterOrEqual, LessOrEqual, IsNull, IsNotNull],
        FactTypes.Text => [EqualTo, NotEqualTo, Contains, In, NotIn, IsNull, IsNotNull],
        _ => [EqualTo, NotEqualTo, In, NotIn, IsNull, IsNotNull],
    };

    public static bool NeedsValue(string op) => op is not (IsNull or IsNotNull);

    public static bool NeedsList(string op) => op is In or NotIn;
}

/// <summary>The outcome of a condition with the reason, written to the step log (explainability, SRS 9.2).</summary>
public sealed record ConditionResult(bool Matched, string Explanation);

/// <summary>
/// Evaluates a condition against the facts of one run. Facts are strings by key (see <see cref="WorkflowFacts"/>);
/// a missing fact is null. Numbers compare as decimals in the invariant culture; everything else compares ordinally,
/// ignoring case, so "PASSED" and "passed" are the same result.
/// </summary>
public static class ConditionEvaluator
{
    public static ConditionResult Evaluate(ConditionGroup group, IReadOnlyDictionary<string, string?> facts)
    {
        var parts = new List<(bool Matched, string Text)>();
        foreach (var rule in group.Rules ?? [])
        {
            facts.TryGetValue(rule.Field, out var actual);
            var matched = Matches(rule, actual);
            parts.Add((matched, $"{rule.Field} {rule.Operator}{Describe(rule)} (is {actual ?? "empty"})"));
        }

        foreach (var nested in group.Groups ?? [])
        {
            var result = Evaluate(nested, facts);
            parts.Add((result.Matched, $"({result.Explanation})"));
        }

        if (parts.Count == 0)
        {
            return new ConditionResult(true, "no rule");
        }

        var any = group.Combine == ConditionGroup.Or;
        var matchedAll = any ? parts.Any(p => p.Matched) : parts.All(p => p.Matched);

        // Explain with the rules that decided it: the matching ones when true, the failing ones when false.
        var deciding = parts.Where(p => p.Matched == matchedAll).Select(p => p.Text).ToList();
        return new ConditionResult(matchedAll, string.Join(any ? " or " : " and ", deciding.Count > 0 ? deciding : parts.Select(p => p.Text)));
    }

    public static bool Matches(ConditionRule rule, string? actual)
    {
        switch (rule.Operator)
        {
            case ConditionOperators.IsNull:
                return string.IsNullOrEmpty(actual);
            case ConditionOperators.IsNotNull:
                return !string.IsNullOrEmpty(actual);
        }

        if (actual is null)
        {
            return rule.Operator is ConditionOperators.NotEqualTo or ConditionOperators.NotIn;
        }

        return rule.Operator switch
        {
            ConditionOperators.EqualTo => Same(actual, rule.Value),
            ConditionOperators.NotEqualTo => !Same(actual, rule.Value),
            ConditionOperators.In => (rule.Values ?? []).Any(v => Same(actual, v)),
            ConditionOperators.NotIn => !(rule.Values ?? []).Any(v => Same(actual, v)),
            ConditionOperators.Contains => rule.Value is not null && actual.Contains(rule.Value, StringComparison.OrdinalIgnoreCase),
            ConditionOperators.GreaterThan => Compare(actual, rule.Value) is > 0,
            ConditionOperators.LessThan => Compare(actual, rule.Value) is < 0,
            ConditionOperators.GreaterOrEqual => Compare(actual, rule.Value) is >= 0,
            ConditionOperators.LessOrEqual => Compare(actual, rule.Value) is <= 0,
            _ => false,
        };
    }

    /// <summary>Problems with a condition; empty when it may be saved for submission.</summary>
    public static IEnumerable<string> Validate(ConditionGroup? group, Func<string, string?> factType)
    {
        if (group is null)
        {
            yield return "condition is required";
            yield break;
        }

        if (group.Depth() > ConditionGroup.MaxDepth)
        {
            yield return $"conditions nest at most {ConditionGroup.MaxDepth} levels";
        }

        if (group.RuleCount() > ConditionGroup.MaxRules)
        {
            yield return $"a condition has at most {ConditionGroup.MaxRules} rules";
        }

        if (group.RuleCount() == 0)
        {
            yield return "condition has no rule";
        }

        foreach (var g in Flatten(group))
        {
            if (g.Combine is not (ConditionGroup.And or ConditionGroup.Or))
            {
                yield return $"combine must be and or or, not '{g.Combine}'";
            }
        }

        foreach (var rule in group.AllRules())
        {
            var type = factType(rule.Field);
            if (type is null)
            {
                yield return $"unknown field '{rule.Field}'";
                continue;
            }

            if (!ConditionOperators.For(type).Contains(rule.Operator))
            {
                yield return $"operator '{rule.Operator}' does not apply to '{rule.Field}'";
                continue;
            }

            if (ConditionOperators.NeedsList(rule.Operator) && rule.Values is not { Count: > 0 })
            {
                yield return $"'{rule.Field} {rule.Operator}' needs at least one value";
            }
            else if (ConditionOperators.NeedsValue(rule.Operator) && !ConditionOperators.NeedsList(rule.Operator) && string.IsNullOrWhiteSpace(rule.Value))
            {
                yield return $"'{rule.Field} {rule.Operator}' needs a value";
            }
            else if (type == FactTypes.Number && ConditionOperators.NeedsValue(rule.Operator) && !ConditionOperators.NeedsList(rule.Operator)
                && !decimal.TryParse(rule.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
            {
                yield return $"'{rule.Field}' compares with a number";
            }
        }
    }

    private static IEnumerable<ConditionGroup> Flatten(ConditionGroup group) => new[] { group }.Concat((group.Groups ?? []).SelectMany(Flatten));

    private static string Describe(ConditionRule rule) =>
        ConditionOperators.NeedsList(rule.Operator) ? $" [{string.Join(", ", rule.Values ?? [])}]" : ConditionOperators.NeedsValue(rule.Operator) ? $" {rule.Value}" : string.Empty;

    private static bool Same(string actual, string? expected)
    {
        if (expected is null)
        {
            return false;
        }

        if (decimal.TryParse(actual, NumberStyles.Number, CultureInfo.InvariantCulture, out var a) && decimal.TryParse(expected, NumberStyles.Number, CultureInfo.InvariantCulture, out var b))
        {
            return a == b;
        }

        return string.Equals(actual.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static int? Compare(string actual, string? expected) =>
        decimal.TryParse(actual, NumberStyles.Number, CultureInfo.InvariantCulture, out var a) && decimal.TryParse(expected, NumberStyles.Number, CultureInfo.InvariantCulture, out var b)
            ? a.CompareTo(b)
            : null;
}

public static class FactTypes
{
    public const string Boolean = "boolean";
    public const string Number = "number";
    public const string Text = "text";
    public const string Choice = "choice";
}

/// <summary>
/// The facts a condition may read (ADR-038 C5). Static facts about the application, one result per activity and
/// per assessment dimension, the product's own questions, and what HTTP steps of the same workflow saved. A
/// condition never reads another country's data: every fact comes from this node's case.
/// </summary>
public static class WorkflowFacts
{
    public const string FirstVisit = "applicant.firstVisit";

    /// <summary>ADR-061: no member's border has confirmed the traveller in person in a way this country counts.</summary>
    public const string PartiallyVerified = "applicant.partiallyVerified";
    public const string VettingBasis = "applicant.vettingBasis";
    public const string Nationality = "applicant.nationality";

    /// <summary>OP item 27: whole years of age, the passport's expiry date and whole months of validity left. Read at receipt; a trip path reads them at the arrival date.</summary>
    public const string ApplicantAge = "applicant.age";
    public const string PassportExpiresOn = "passport.expiresOn";
    public const string PassportMonthsValidLeft = "passport.monthsValidLeft";
    public const string Expedited = "application.expedited";
    public const string Priority = "application.priority";
    /// <summary>OP item 25: the home or primary country approved the application before it reached this country.</summary>
    public const string FirstApproved = "application.firstApproved";
    public const string AllSatisfied = "assessment.allSatisfied";
    public const string ActivityPrefix = "activity.";
    public const string FindingPrefix = "finding.";
    public const string AnswerPrefix = "answer.";
    public const string HttpPrefix = "http.";

    /// <summary>ADR-071: the result of one information-request step, info.&lt;stepId&gt;.result (passed or failed), so two such steps do not overwrite each other.</summary>
    public const string InformationPrefix = "info.";

    /// <summary>ADR-049 decision 5: this country's risk level of the case and its two axes.</summary>
    public const string RiskPrefix = "risk.";
    public const string RiskLevel = "risk.level";
    public const string RiskLikelihood = "risk.likelihood";
    public const string RiskSeverity = "risk.severity";

    /// <summary>ADR-069: the matrix that produced the level: DEFAULT, or a library code (without its version).</summary>
    public const string RiskMatrix = "risk.matrix";

    /// <summary>ADR-041: set when a run is reopened for a declared trip; absent otherwise.</summary>
    public const string TripMode = "trip.mode";
    public const string TripDaysToArrival = "trip.daysToArrival";

    /// <summary>ADR-063 (walkthrough item 14): what the traveller declared for the trip, and whether the identity re-check ran.</summary>
    public const string TripPurpose = "trip.purpose";
    public const string TripStayDays = "trip.stayDays";
    public const string TripIdentityRechecked = "trip.identityRechecked";

    /// <summary>
    /// ADR-074: the entry right the traveller holds for this country at trip time (none when the country asks for none):
    /// its type code, entries left (999 when unlimited, 0 when none) and the country's eVisa reference.
    /// </summary>
    public const string TripEntryRightType = "trip.entryRight.type";
    public const string TripEntriesLeft = "trip.entryRight.entriesLeft";
    public const string TripEvisaReference = "trip.entryRight.evisaReference";
    public const int UnlimitedEntries = 999;

    /// <summary>ADR-063 (walkthrough item 5): this country's own earlier decisions on the person (by document or identity lookup).</summary>
    public const string PreviouslyRefused = "history.previouslyRefused";
    public const string PreviouslyGranted = "history.previouslyGranted";
    public const string PreviousRefusals = "history.previousRefusals";
    public const string PreviouslyRevoked = "history.previouslyRevoked";

    public static readonly IReadOnlyList<string> TripModes = ["air", "sea", "land"];

    public static readonly IReadOnlyList<string> ActivityValues = [ActivityResults.Passed, ActivityResults.Review, ActivityResults.Failed, ActivityResults.Skipped, ActivityResults.Requested, "unavailable", "clear", "possibleMatch", "match"];

    public static readonly IReadOnlyList<string> FindingValues = Enum.GetNames<Vnti.Core.Domain.Enums.FindingOutcome>();

    public static readonly IReadOnlyList<string> VettingValues = ["home", "visited", "firstVisit", "resident"];

    /// <summary>Facts that come from the submission package and the case references alone (no database).</summary>
    public static Dictionary<string, string?> FromPackage(Messaging.SubmissionPackageV1 package, string applicationNumber, string productCode, int productVersion, bool expedited, bool priority, DateOnly asOf)
    {
        static string Bool(bool value) => value ? "true" : "false";
        var firstVisit = package.Applicant.VettingBasis == Vnti.Core.Domain.Constants.VettingBases.FirstVisit || package.Evidence.Any(e => e.VettingBasis == Vnti.Core.Domain.Constants.VettingBases.FirstVisit);
        var facts = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [FirstVisit] = Bool(firstVisit),
            // Any member's confirmation counts here; the node replaces it with its own reading of its settings (ADR-061).
            [PartiallyVerified] = Bool(Identity.PartialVerification.IsPartialFor(package.Applicant, package.Evidence, string.Empty, trustsOthers: true)),
            [VettingBasis] = package.Applicant.VettingBasis ?? package.Evidence.Select(e => e.VettingBasis).FirstOrDefault(v => v is not null),
            [Nationality] = package.Applicant.Nationality,
            [Expedited] = Bool(expedited),
            [Priority] = Bool(priority),
            [FirstApproved] = Bool(package.FirstApprovedBy is not null),
            [PassportExpiresOn] = package.Document.ExpiresOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            [HttpFacts.ApplicationNumber] = applicationNumber,
            [HttpFacts.ProductCode] = productCode,
            [HttpFacts.ProductVersion] = productVersion.ToString(CultureInfo.InvariantCulture),
        };

        foreach (var (question, answer) in package.Answers)
        {
            facts[AnswerPrefix + question] = answer;
        }

        foreach (var (key, value) in DatedFacts(package.Applicant.DateOfBirth, package.Document.ExpiresOn, asOf))
        {
            facts[key] = value;
        }

        return facts;
    }

    /// <summary>Age and passport validity on a given day (receipt, or a trip's arrival date).</summary>
    public static Dictionary<string, string?> DatedFacts(DateOnly dateOfBirth, DateOnly passportExpiresOn, DateOnly asOf) => new(StringComparer.Ordinal)
    {
        [ApplicantAge] = WholeYears(dateOfBirth, asOf).ToString(CultureInfo.InvariantCulture),
        [PassportMonthsValidLeft] = WholeMonths(asOf, passportExpiresOn).ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>Completed years from one day to another (a birthday on 29 February counts on 28 February in other years).</summary>
    public static int WholeYears(DateOnly from, DateOnly to)
    {
        var years = to.Year - from.Year;
        var anniversary = SafeDate(to.Year, from.Month, from.Day);
        return anniversary > to ? years - 1 : years;
    }

    /// <summary>Completed months from one day to another; at most -1 when the second day is earlier (an expired passport is never "0 months left").</summary>
    public static int WholeMonths(DateOnly from, DateOnly to)
    {
        if (to < from)
        {
            return Math.Min(-1, -WholeMonths(to, from));
        }

        var months = ((to.Year - from.Year) * 12) + to.Month - from.Month;
        var stepped = from.AddMonths(months);
        return stepped > to ? months - 1 : months;
    }

    private static DateOnly SafeDate(int year, int month, int day) => new(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));

    /// <summary>The type of a field in the context of a definition, or null when the field is unknown.</summary>
    public static string? TypeOf(string field, WorkflowDefinition workflow, IReadOnlyList<Messaging.QuestionDefinition>? questions)
    {
        switch (field)
        {
            case FirstVisit or PartiallyVerified or Expedited or Priority or FirstApproved or AllSatisfied or TripIdentityRechecked or PreviouslyRefused or PreviouslyGranted or PreviouslyRevoked:
                return FactTypes.Boolean;
            case VettingBasis:
                return FactTypes.Choice;
            case Nationality or RiskMatrix:
                return FactTypes.Text;
            case TripMode:
                return FactTypes.Choice;
            case TripPurpose or TripEntryRightType or TripEvisaReference:
                return FactTypes.Text;
            case PassportExpiresOn:
                return FactTypes.Text;
            case TripDaysToArrival or TripStayDays or TripEntriesLeft or ApplicantAge or PassportMonthsValidLeft or RiskLikelihood or RiskSeverity or PreviousRefusals:
                return FactTypes.Number;
            case RiskLevel:
                return FactTypes.Choice;
        }

        if (field.StartsWith(ActivityPrefix, StringComparison.Ordinal))
        {
            return WorkflowActivities.All.Contains(field[ActivityPrefix.Length..]) ? FactTypes.Choice : null;
        }

        if (field.StartsWith(FindingPrefix, StringComparison.Ordinal))
        {
            return Enum.TryParse<Vnti.Core.Domain.Enums.AssessmentDimension>(field[FindingPrefix.Length..], ignoreCase: false, out _) ? FactTypes.Choice : null;
        }

        if (field.StartsWith(AnswerPrefix, StringComparison.Ordinal))
        {
            var id = field[AnswerPrefix.Length..];
            return questions?.FirstOrDefault(q => q.Id == id) is { } q ? (q.Kind is "number" ? FactTypes.Number : q.Kind is "boolean" or "yesNo" ? FactTypes.Boolean : FactTypes.Text) : null;
        }

        if (field.StartsWith(HttpPrefix, StringComparison.Ordinal))
        {
            // http.<stepId>.status | http.<stepId>.result | http.<stepId>.<output>
            var rest = field[HttpPrefix.Length..];
            var dot = rest.LastIndexOf('.');
            if (dot <= 0)
            {
                return null;
            }

            var step = workflow.Steps.FirstOrDefault(s => s.Id == rest[..dot] && (s.Type == StepTypes.Http || (s.Type == StepTypes.Activity && ActivityCatalogue.IsCatalogueCode(s.Activity))));
            var name = rest[(dot + 1)..];
            return step is null ? null : name switch
            {
                "status" => FactTypes.Number,
                "result" => FactTypes.Choice,
                _ => step.Http?.Outputs?.Any(o => o.Name == name) == true ? FactTypes.Text : null,
            };
        }

        if (field.StartsWith(InformationPrefix, StringComparison.Ordinal) && field.EndsWith(".result", StringComparison.Ordinal))
        {
            var id = field[InformationPrefix.Length..^".result".Length];
            return workflow.Steps.Any(s => s.Id == id && s.Type == StepTypes.Activity && (s.Activity == WorkflowActivities.RequestInformation || ActivityCatalogue.IsCatalogueCode(s.Activity))) ? FactTypes.Choice : null;
        }

        return null;
    }
}
