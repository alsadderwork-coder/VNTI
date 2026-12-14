using System.Text.Json;
using System.Text.Json.Serialization;
using Vnti.Core.Domain.Assessments;
using Vnti.Core.Services.Messaging;
using IdentityRules = Vnti.Core.Services.Identity;

namespace Vnti.Core.Services.Catalogue;

/// <summary>
/// The full definition of a product version (FR-CAT, ADR-007, ADR-008): public publication (fees,
/// questions, validity), policy rules and the workflow. Rules and conditions are a closed vocabulary;
/// there is no expression language and nothing is evaluated as code.
/// </summary>
public sealed record ProductDefinition(
    string Description,
    string Currency,
    IReadOnlyList<FeeLineDefinition> Fees,
    IReadOnlyList<QuestionDefinition> Questions,
    int ValidityDays,
    int MaxStayDays,
    bool ExpediteAvailable,
    IReadOnlyList<RuleDefinition> Rules,
    WorkflowDefinition Workflow,
    int? ReconsiderationDays = null,
    int? RescreeningDays = null,
    string? FinancialEvidence = null,
    IReadOnlyList<string>? FinancialAssertions = null,
    Movement.StayRules? Stay = null,
    IdentityRequirements? Identity = null,
    ProcessingTargets? Targets = null)
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = false,
    };

    public ProductPublication ToPublication() =>
        new(Description, Currency, Fees, Questions, ValidityDays, MaxStayDays, ExpediteAvailable, ReconsiderationDays, FinancialEvidence, FinancialAssertions, Identity, Targets);

    public static ProductDefinition Parse(string json) =>
        JsonSerializer.Deserialize<ProductDefinition>(json, JsonOptions) ?? throw new JsonException("Empty product definition.");

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>All problems that prevent publication. Empty when the definition can be published.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(Currency) || Currency.Length != 3)
        {
            problems.Add("currency must be an ISO 4217 code");
        }

        if (Fees is null || Questions is null || Rules is null || Workflow?.Steps is null)
        {
            problems.Add("fees, questions, rules and workflow.steps are required");
            return problems;
        }

        foreach (var fee in Fees)
        {
            if (fee.Amount < 0)
            {
                problems.Add($"fee '{fee.Code}' is negative");
            }

            if (fee.AppliesWhen is not (FeeConditions.Always or FeeConditions.Expedited))
            {
                problems.Add($"fee '{fee.Code}' has unknown condition '{fee.AppliesWhen}'");
            }
        }

        if (Fees.Select(f => f.Code).Distinct(StringComparer.Ordinal).Count() != Fees.Count)
        {
            problems.Add("fee codes must be unique");
        }

        if (ValidityDays <= 0 || MaxStayDays <= 0)
        {
            problems.Add("validityDays and maxStayDays must be positive");
        }

        var questionIds = Questions.Select(q => q.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var question in Questions.Where(q => q.Kind is not ("text" or "number" or "date")))
        {
            problems.Add($"question '{question.Id}' has unknown kind '{question.Kind}'");
        }

        if (Rules.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() != Rules.Count)
        {
            problems.Add("rule ids must be unique");
        }

        foreach (var rule in Rules)
        {
            problems.AddRange(rule.Validate(questionIds));
        }

        // FR-PAY-014: expedited processing is a tier with its own fee line and decision target.
        if (Targets?.StandardHours is < 1 or > 8760 || Targets?.ExpeditedHours is < 1 or > 8760)
        {
            problems.Add("targets.standardHours and targets.expeditedHours must be between 1 and 8760 when set");
        }

        if (ExpediteAvailable && Targets?.ExpeditedHours is null)
        {
            problems.Add("a product with expedited processing must set targets.expeditedHours");
        }

        if (ExpediteAvailable && !Fees.Any(f => f.AppliesWhen == FeeConditions.Expedited))
        {
            problems.Add("a product with expedited processing must have an expedited fee line");
        }

        if (Targets is { StandardHours: { } standard, ExpeditedHours: { } expedited } && expedited >= standard)
        {
            problems.Add("targets.expeditedHours must be shorter than targets.standardHours");
        }

        if (RescreeningDays is < 1 or > 365)
        {
            problems.Add("rescreeningDays must be between 1 and 365 when set");
        }

        if (ReconsiderationDays is < 1 or > 365)
        {
            problems.Add("reconsiderationDays must be between 1 and 365 when set");
        }

        // FR-FIN-001, 002, 015: financial evidence is off, optional or required per product, and the
        // product names the assertion groups it is authorised to receive.
        if (FinancialEvidence is not (null or FinancialEvidenceModes.None or FinancialEvidenceModes.Optional or FinancialEvidenceModes.Required))
        {
            problems.Add("financialEvidence must be none, optional or required");
        }

        if (FinancialAssertions?.FirstOrDefault(f => !FinancialAssertionFields.All.Contains(f)) is { } unknownField)
        {
            problems.Add($"financialAssertions has unknown group '{unknownField}'");
        }

        if (Rules.Any(r => r.Kind == RuleKinds.FinancialEvidence))
        {
            if (FinancialEvidence is null or FinancialEvidenceModes.None)
            {
                problems.Add("a financialEvidence rule needs financialEvidence optional or required");
            }

            if (FinancialAssertions is null || !FinancialAssertions.Contains(FinancialAssertionFields.Balances) || !FinancialAssertions.Contains(FinancialAssertionFields.Quality))
            {
                problems.Add("a financialEvidence rule needs the balances and quality assertion groups");
            }
        }

        if (Stay is not null)
        {
            problems.AddRange(Stay.Validate());
        }

        if (Identity?.NameScripts?.FirstOrDefault(s => !IdentityRules.NameScripts.IsKnown(s)) is { } unknownScript)
        {
            problems.Add($"identity.nameScripts has unknown script '{unknownScript}' (ISO 15924 codes: {string.Join(", ", IdentityRules.NameScripts.All)})");
        }

        if (Identity?.SupportingDocuments?.FirstOrDefault(d => d is not (IdentityRules.DocumentTypes.NationalIdentity or IdentityRules.DocumentTypes.ResidencePermit) && (d.Length is < 1 or > 4 || !d.All(char.IsAsciiLetterOrDigit))) is { } badType)
        {
            problems.Add($"identity.supportingDocuments has an invalid type code '{badType}'");
        }

        if (Identity?.SupportingDocuments?.Contains(IdentityRules.DocumentTypes.Passport) == true)
        {
            problems.Add("identity.supportingDocuments cannot list the passport; it is always the travel document");
        }

        problems.AddRange(Workflow.Validate());
        return problems;
    }
}

public static class FinancialEvidenceModes
{
    public const string None = "none";
    public const string Optional = "optional";
    public const string Required = "required";
}

public static class FeeConditions
{
    public const string Always = "always";
    public const string Expedited = "expedited";
}

public static class RuleKinds
{
    public const string EvidencePassed = "evidencePassed";
    public const string ChipVerified = "chipVerified";
    public const string CheckClear = "checkClear";
    public const string FundsPerDay = "fundsPerDay";
    public const string DocumentValidity = "documentValidity";
    public const string MaxStay = "maxStay";
    public const string NationalityIn = "nationalityIn";

    /// <summary>Evidence came from a provider whose declared processing location and assurance the destination accepts (FR-KYC-007).</summary>
    public const string ProviderAccepted = "providerAccepted";
    public const string FinancialEvidence = "financialEvidence";
}

/// <summary>One policy rule. Which optional fields apply depends on <see cref="Kind"/>.</summary>
public sealed record RuleDefinition(
    string Id,
    AssessmentDimension Dimension,
    string Kind,
    string? Evidence = null,
    decimal? MinConfidence = null,
    string? Check = null,
    string? Answer = null,
    string? StayAnswer = null,
    decimal? MinPerDay = null,
    int? MinMonths = null,
    IReadOnlyList<string>? Values = null,
    int? MaxAgeDays = null,
    decimal? MinQuality = null,
    int? MinAssurance = null,
    bool? VerifiedSourceOnly = null)
{
    public IEnumerable<string> Validate(IReadOnlySet<string> questionIds)
    {
        string? NeedsAnswer(string? answer, string field) =>
            answer is null || !questionIds.Contains(answer) ? $"rule '{Id}': {field} must name a question" : null;

        if (MaxAgeDays is < 1 || MinQuality is < 0 or > 1 || MinAssurance is < 0)
        {
            yield return $"rule '{Id}': maxAgeDays must be positive, minQuality between 0 and 1, minAssurance not negative";
        }

        var problem = Kind switch
        {
            RuleKinds.EvidencePassed => Evidence is null || !Enum.TryParse<Domain.Travellers.EvidenceKind>(Evidence, out _) ? $"rule '{Id}': unknown evidence kind" : null,
            RuleKinds.ChipVerified => null,
            RuleKinds.CheckClear => Check is not (CheckKinds.Screening or CheckKinds.Sltd) ? $"rule '{Id}': unknown check" : null,
            RuleKinds.FundsPerDay => NeedsAnswer(Answer, "answer") ?? NeedsAnswer(StayAnswer, "stayAnswer") ?? (MinPerDay is null ? $"rule '{Id}': minPerDay required" : null),
            RuleKinds.DocumentValidity => NeedsAnswer(Answer, "answer") ?? (MinMonths is null ? $"rule '{Id}': minMonths required" : null),
            RuleKinds.MaxStay => NeedsAnswer(Answer, "answer"),
            RuleKinds.NationalityIn => Values is not { Count: > 0 } ? $"rule '{Id}': values required" : null,
            RuleKinds.ProviderAccepted => Values is not { Count: > 0 } ? $"rule '{Id}': values (accepted processing locations) required"
                : Evidence is not null && !Enum.TryParse<Domain.Travellers.EvidenceKind>(Evidence, out _) ? $"rule '{Id}': unknown evidence kind" : null,
            RuleKinds.FinancialEvidence => NeedsAnswer(StayAnswer, "stayAnswer") ?? (MinPerDay is null ? $"rule '{Id}': minPerDay required" : null),
            _ => $"rule '{Id}': unknown kind '{Kind}'",
        };
        if (problem is not null)
        {
            yield return problem;
        }
    }
}

public static class CheckKinds
{
    public const string Screening = "screening";
    public const string Sltd = "sltd";
}

public static class StepTypes
{
    public const string ExternalCheck = "externalCheck";
    public const string Policy = "policy";
    public const string Branch = "branch";
    public const string HumanTask = "humanTask";
    public const string AutoGrant = "autoGrant";
    public const string End = "end";
}

public static class BranchConditions
{
    /// <summary>True when every finding of the latest assessment round is Satisfied.</summary>
    public const string AllSatisfied = "allSatisfied";
}

public sealed record WorkflowStep(string Id, string Type, string? Next = null, string? Check = null, string? When = null, string? Then = null, string? Else = null, string? Role = null);

/// <summary>
/// A workflow: steps run from the first in order of their links. The graph must be acyclic and every
/// path must end, so an instance always terminates. Business activities are the step types only.
/// </summary>
public sealed record WorkflowDefinition(IReadOnlyList<WorkflowStep> Steps)
{
    public WorkflowStep First => Steps[0];

    public WorkflowStep Get(string id) => Steps.FirstOrDefault(s => s.Id == id)
        ?? throw new InvalidOperationException($"Workflow has no step '{id}'.");

    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (Steps.Count == 0)
        {
            return ["workflow has no steps"];
        }

        var ids = Steps.Select(s => s.Id).ToList();
        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Count)
        {
            problems.Add("workflow step ids must be unique");
        }

        var known = ids.ToHashSet(StringComparer.Ordinal);
        foreach (var step in Steps)
        {
            IEnumerable<string?> targets = step.Type switch
            {
                StepTypes.Branch => [step.Then, step.Else],
                StepTypes.End => [],
                _ => [step.Next],
            };
            foreach (var target in targets)
            {
                if (target is null || !known.Contains(target))
                {
                    problems.Add($"step '{step.Id}' links to unknown step '{target}'");
                }
            }

            switch (step.Type)
            {
                case StepTypes.ExternalCheck when step.Check is not (CheckKinds.Screening or CheckKinds.Sltd):
                    problems.Add($"step '{step.Id}': unknown check '{step.Check}'");
                    break;
                case StepTypes.Branch when step.When != BranchConditions.AllSatisfied:
                    problems.Add($"step '{step.Id}': unknown condition '{step.When}'");
                    break;
                case StepTypes.HumanTask when string.IsNullOrWhiteSpace(step.Role):
                    problems.Add($"step '{step.Id}': role required");
                    break;
                case StepTypes.ExternalCheck or StepTypes.Policy or StepTypes.Branch or StepTypes.HumanTask or StepTypes.AutoGrant or StepTypes.End:
                    break;
                default:
                    problems.Add($"step '{step.Id}': unknown type '{step.Type}'");
                    break;
            }
        }

        if (problems.Count == 0 && HasCycle())
        {
            problems.Add("workflow must not contain cycles");
        }

        if (problems.Count == 0 && !Steps.Any(s => s.Type == StepTypes.HumanTask))
        {
            problems.Add("workflow needs a humanTask step: automated processing may never refuse, so a human path is required");
        }

        return problems;
    }

    private bool HasCycle()
    {
        var state = new Dictionary<string, int>(StringComparer.Ordinal);
        bool Visit(string id)
        {
            if (state.TryGetValue(id, out var s))
            {
                return s == 1;
            }

            state[id] = 1;
            var step = Get(id);
            var next = step.Type switch
            {
                StepTypes.Branch => new[] { step.Then!, step.Else! },
                StepTypes.End => [],
                _ => [step.Next!],
            };
            if (next.Any(Visit))
            {
                return true;
            }

            state[id] = 2;
            return false;
        }

        return Visit(First.Id);
    }
}
