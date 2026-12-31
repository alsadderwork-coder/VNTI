using System.Text.Json;
using System.Text.Json.Serialization;
using Vnti.Core.Domain.Enums;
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
    IdentityRequirements? Identity = null,
    ProcessingTargets? Targets = null,
    string? FeeDue = null,
    string? FirstApproval = null,
    ProductBenefits? Benefits = null,
    IReadOnlyList<string>? TravelDocuments = null,
    string? NationalAuthorisation = null,
    string? Kind = null,
    ServiceContent? Content = null,
    IReadOnlyList<AttachmentRequirement>? Attachments = null,
    int? MaxEntries = null,
    string? DefaultLanguage = null,
    IReadOnlyDictionary<string, IReadOnlyList<LookupOption>>? Lookups = null,
    IReadOnlyList<NationalityWorkflow>? NationalityWorkflows = null,
    IReadOnlyList<ApplicantForm>? Forms = null,
    bool? PaymentRequired = null,
    IReadOnlyList<EntryTypeDefinition>? EntryTypes = null)
{
    public const int MaxNationalityWorkflows = 10;

    /// <summary>
    /// ADR-072: every lookup the definition names: its own lookups, its choice questions and the list controls of its
    /// copied-in forms. Submission takes these from the country's lookup library.
    /// </summary>
    public IEnumerable<string> LookupNames() =>
        (Lookups?.Keys ?? [])
            .Concat(Questions.Where(q => q.Kind == QuestionDefinition.Choice && !string.IsNullOrWhiteSpace(q.Lookup)).Select(q => q.Lookup!))
            .Concat((Forms ?? []).SelectMany(f => f.Layout?.Controls() ?? []).Where(c => c.Kind == FormControlKinds.ComboList && !string.IsNullOrWhiteSpace(c.Lookup)).Select(c => c.Lookup!))
            .Distinct(StringComparer.Ordinal);

    /// <summary>ADR-059: false when adding this country to an application costs nothing; fees are then not charged.</summary>
    public bool TakesPayment => PaymentRequired != false;

    /// <summary>ADR-059: the form an applicant of this nationality fills in, or null.</summary>
    public ApplicantForm? FormFor(string? nationality) => ApplicantForms.For(Forms, nationality);

    /// <summary>ADR-059: the service's questions and the fields of the applicant's form.</summary>
    public IReadOnlyList<QuestionDefinition> QuestionsFor(string? nationality) => ApplicantForms.QuestionsFor(Questions, Forms, nationality, ContentLanguage);

    /// <summary>ADR-049 decision 6: the variant for an applicant's nationality (ICAO code), or null for the default workflow.</summary>
    public string? VariantFor(string? nationality) =>
        nationality is null ? null : NationalityWorkflows?.FirstOrDefault(v => v.Nationalities.Contains(nationality, StringComparer.Ordinal))?.Name;

    /// <summary>The workflow a case runs: the named variant, or the default when it is null or no longer exists.</summary>
    public WorkflowDefinition WorkflowFor(string? variant) =>
        variant is null ? Workflow : NationalityWorkflows?.FirstOrDefault(v => v.Name == variant)?.Workflow ?? Workflow;

    /// <summary>
    /// OP item 11: the workflow a running case follows. When the country's screening workflow was put in front of the
    /// service's workflow at receipt, the instance holds that combined copy; otherwise the variant's or the default.
    /// </summary>
    public WorkflowDefinition WorkflowFor(string? variant, string? instanceWorkflowJson) =>
        instanceWorkflowJson is { Length: > 0 } json ? JsonSerializer.Deserialize<WorkflowDefinition>(json, JsonOptions) ?? WorkflowFor(variant) : WorkflowFor(variant);

    /// <summary>ADR-093: what the instance runs now: the trip workflow chosen in Country settings while a trip is checked, else its own.</summary>
    public WorkflowDefinition WorkflowFor(Domain.Entities.WorkflowInstance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return instance is { TripCheckId: not null, TripWorkflowJson: { Length: > 0 } json } && JsonSerializer.Deserialize<WorkflowDefinition>(json, JsonOptions) is { } trip
            ? trip
            : WorkflowFor(instance.Variant, instance.WorkflowJson);
    }

    /// <summary>The default workflow and every variant, each with its label for messages.</summary>
    public IEnumerable<(string Label, WorkflowDefinition Workflow)> AllWorkflows() =>
        new[] { ("workflow", Workflow) }.Concat((NationalityWorkflows ?? []).Select(v => ($"workflow '{v.Name}'", v.Workflow)));

    /// <summary>The language the content is always written in (ADR-040 amendment); English when not set.</summary>
    public string ContentLanguage => string.IsNullOrWhiteSpace(DefaultLanguage) ? ContentLanguages.Default : DefaultLanguage;

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = false,
    };

    public ProductPublication ToPublication(PlatformFeeSnapshot? platformFee = null) =>
        new(Description, Currency, Fees, Questions, ValidityDays, MaxStayDays, ExpediteAvailable, ReconsiderationDays, FinancialEvidence, FinancialAssertions, Identity, Targets, FirstApproval, Benefits, TravelDocuments, NationalAuthorisation, Kind,
            Content, Attachments, MaxEntries, platformFee, DefaultLanguage, Lookups, Forms, PaymentRequired, EntryTypes);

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

            // FR-PAY-008, 009: who the line is for, where it settles, its included tax and exemptions.
            // ADR-032 A4: the destination's lines go to the government; the operator adds its platform fee itself.
            if (fee.Recipient is not (null or FeeRecipients.Government))
            {
                problems.Add($"fee '{fee.Code}' recipient must be government: the platform fee comes from the operator's schedule");
            }

            if (fee.Code == Payments.PlatformFee.LineCode)
            {
                problems.Add($"fee code '{fee.Code}' is reserved for the operator's platform fee");
            }

            if (fee.AccountCode is { } code && (code.Length is < 1 or > 32 || !code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_')))
            {
                problems.Add($"fee '{fee.Code}' account code must be 1 to 32 letters, digits, '-', '.' or '_'");
            }

            if (fee.TaxRatePercent is < 0 or > 100)
            {
                problems.Add($"fee '{fee.Code}' tax rate must be between 0 and 100 percent");
            }

            if (fee.ExemptNationalities?.FirstOrDefault(n => n.Length != 3 || !n.All(char.IsAsciiLetterUpper)) is { } nationality)
            {
                problems.Add($"fee '{fee.Code}' exempt nationality '{nationality}' is not an ICAO alpha-3 code");
            }
        }

        // ADR-040: what the traveller reads, the documents to attach and the entry limit.
        if (Content is not null)
        {
            problems.AddRange(Content.Validate(ContentLanguage));
        }

        if (Attachments is { Count: > AttachmentRequirement.MaxCount })
        {
            problems.Add($"at most {AttachmentRequirement.MaxCount} attachments");
        }

        foreach (var attachment in Attachments ?? [])
        {
            problems.AddRange(attachment.Validate(ContentLanguage));
        }

        if (Attachments is not null && Attachments.Select(a => a.Code).Distinct(StringComparer.Ordinal).Count() != Attachments.Count)
        {
            problems.Add("attachment codes must be unique");
        }

        if (MaxEntries is < 1 or > 999)
        {
            problems.Add("maxEntries must be between 1 and 999 when set; leave it empty for multiple entries");
        }

        if (!ContentLanguages.IsValidTag(ContentLanguage))
        {
            problems.Add($"defaultLanguage '{ContentLanguage}' is not a language code");
        }

        foreach (var fee in Fees)
        {
            if (fee.Labels is not null)
            {
                problems.AddRange(ContentLanguages.CheckKeys(fee.Labels.Keys, $"fee '{fee.Code}' labels", ContentLanguage, requireDefault: false));
                if (fee.Labels.Values.Any(v => v?.Length > 120))
                {
                    problems.Add($"fee '{fee.Code}': labels at most 120 characters");
                }
            }

            if (fee.Description is not null)
            {
                problems.AddRange(fee.Description.Validate($"fee '{fee.Code}' description", ContentLanguage, 500));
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
        // ADR-042: kinds, choice questions and their lookups (labels and options checked with the content).
        problems.AddRange(Lookup.Validate(Questions, Lookups, ContentLanguage));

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

        // FR-PAY-012: the fee is due at submission (default) or at a payment activity placed in the workflow.
        if (FeeDue is not (null or FeeDueStages.Submission or FeeDueStages.Workflow))
        {
            problems.Add("feeDue must be submission or workflow");
        }

        foreach (var (label, workflow) in AllWorkflows())
        {
            var paymentSteps = workflow.Steps?.Count(s => s.Type == StepTypes.Activity && s.Activity == WorkflowActivities.Payment) ?? 0;
            if (FeeDue == FeeDueStages.Workflow && paymentSteps != 1)
            {
                problems.Add($"feeDue workflow needs exactly one payment activity step in the {label}");
            }

            if (FeeDue != FeeDueStages.Workflow && paymentSteps > 0)
            {
                problems.Add($"a payment activity step needs feeDue workflow ({label})");
            }
        }

        // OP item 25: how the service uses the home or primary country's first approval.
        if (FirstApproval is not (null or FirstApprovalModes.None or FirstApprovalModes.Accepted or FirstApprovalModes.Required))
        {
            problems.Add("firstApproval must be none, accepted or required");
        }

        if (Identity is { EmployerRequired: true, Employer: false })
        {
            problems.Add("identity.employerRequired needs identity.employer");
        }

        if (Identity is { AddressRequired: true, Address: false })
        {
            problems.Add("identity.addressRequired needs identity.address");
        }

        // ADR-033 R1: a product lists the travel documents it accepts; only travel-document types qualify.
        if (TravelDocuments is not null)
        {
            if (TravelDocuments.Count == 0 || TravelDocuments.Distinct(StringComparer.Ordinal).Count() != TravelDocuments.Count)
            {
                problems.Add("travelDocuments must list at least one document type, each once");
            }

            foreach (var type in TravelDocuments.Where(t => !IdentityRules.DocumentTypes.IsTravelDocument(t)))
            {
                problems.Add($"travelDocuments: '{type}' is not a travel document type");
            }
        }

        // ADR-033 R2: a linked product is registered in the destination's national ETA or eVisa system.
        if (NationalAuthorisation is not (null or NationalAuthorisationModes.None or NationalAuthorisationModes.Linked))
        {
            problems.Add("nationalAuthorisation must be none or linked");
        }

        // ADR-033 R4: a lane enrolment grants lanes only, with no visa effect.
        if (Kind is not (null or ProductKinds.Authorisation or ProductKinds.LaneEnrolment or ProductKinds.HomeApproval))
        {
            problems.Add("kind must be authorisation, laneEnrolment or homeApproval");
        }

        // ADR-049 decision 1: a home approval decides for the traveller's own country only; it grants nothing to travel.
        // It may ask for documents (ADR-049 as amended, Ahmad 23 December 2026).
        if (Kind == ProductKinds.HomeApproval)
        {
            if (Benefits?.FastTrackLanes == true || NationalAuthorisation == NationalAuthorisationModes.Linked || FirstApprovalModes.Uses(FirstApproval))
            {
                problems.Add("a homeApproval product has no lanes, national link or first approval use");
            }

            if (AllWorkflows().Any(w => w.Workflow.Steps?.Any(s => s.Type == StepTypes.Activity && s.Activity is WorkflowActivities.CardIssuance or WorkflowActivities.ConsultIssuer) == true))
            {
                problems.Add("a homeApproval workflow cannot issue a card or consult the issuer");
            }
        }

        problems.AddRange(NationalityWorkflowProblems());

        // ADR-059: forms per nationality, and whether adding the country takes a payment.
        problems.AddRange(ApplicantForms.Validate(Forms, Questions, Lookups, ContentLanguage, resolved: true));
        if (!TakesPayment && FeeDue == FeeDueStages.Workflow)
        {
            problems.Add("a service that takes no payment cannot have its fee due at a payment step");
        }

        if (!TakesPayment && Kind == ProductKinds.HomeApproval)
        {
            problems.Add("paymentRequired applies to destination services only");
        }

        // ADR-074 as amended (Ahmad, 22 December 2026): only the home country charges at application. A destination
        // charges at trip time, through its entry types, and never holds a case for payment before its review.
        if (Kind != ProductKinds.HomeApproval && (Fees.Count > 0 || PaymentRequired == true || FeeDue == FeeDueStages.Workflow))
        {
            problems.Add("a destination service charges nothing at application: remove its fees and sell entry types at trip time");
        }

        // ADR-074: entry rights sold at trip time to the nationalities that need a visa.
        problems.AddRange(EntryTypeDefinition.Validate(EntryTypes, ContentLanguage));
        if (EntryTypes is { Count: > 0 } && Kind == ProductKinds.HomeApproval)
        {
            problems.Add("entry types belong to destination services, not to the home approval");
        }

        if (Kind == ProductKinds.LaneEnrolment)
        {
            if (Benefits?.FastTrackLanes != true)
            {
                problems.Add("a laneEnrolment product needs benefits.fastTrackLanes");
            }

            if (NationalAuthorisation == NationalAuthorisationModes.Linked)
            {
                problems.Add("a laneEnrolment product has no visa effect and cannot be linked to a national authorisation");
            }
        }

        problems.AddRange(Workflow.Validate(Questions));
        foreach (var variant in NationalityWorkflows ?? [])
        {
            problems.AddRange((variant.Workflow?.Steps is null ? ["workflow has no steps"] : variant.Workflow.Validate(Questions)).Select(p => $"workflow '{variant.Name}': {p}"));
        }

        return problems;
    }

    private IEnumerable<string> NationalityWorkflowProblems()
    {
        var variants = NationalityWorkflows ?? [];
        if (variants.Count > MaxNationalityWorkflows)
        {
            yield return $"at most {MaxNationalityWorkflows} nationality workflows";
        }

        if (variants.Select(v => v.Name).Distinct(StringComparer.Ordinal).Count() != variants.Count)
        {
            yield return "nationality workflow names must be unique";
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var variant in variants)
        {
            if (string.IsNullOrWhiteSpace(variant.Name) || variant.Name.Length > 60)
            {
                yield return "a nationality workflow needs a name of 1 to 60 characters";
            }

            if (variant.Nationalities is not { Count: > 0 })
            {
                yield return $"workflow '{variant.Name}': list at least one nationality";
                continue;
            }

            foreach (var code in variant.Nationalities)
            {
                if (code.Length != 3 || !code.All(char.IsAsciiLetterUpper))
                {
                    yield return $"workflow '{variant.Name}': '{code}' is not an ICAO nationality code (three capital letters)";
                }
                else if (!seen.Add(code))
                {
                    yield return $"nationality {code} is in more than one workflow";
                }
            }
        }
    }
}

/// <summary>ADR-049 decision 6: a workflow this country runs for applicants of the listed nationalities (ICAO codes).</summary>
public sealed record NationalityWorkflow(string Name, IReadOnlyList<string> Nationalities, WorkflowDefinition Workflow);

public static class FinancialEvidenceModes
{
    public const string None = "none";
    public const string Optional = "optional";
    public const string Required = "required";
}

public static class FeeDueStages
{
    public const string Submission = "submission";
    public const string Workflow = "workflow";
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

    /// <summary>The latest result of a workflow activity (chip, identity, financial, payment, screening, SLTD).</summary>
    public const string ActivityPassed = "activityPassed";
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
    bool? VerifiedSourceOnly = null,
    string? Category = null)
{
    /// <summary>Longest rule category label (ADR-045: categories group rules for reading only; there is no combined score).</summary>
    public const int MaxCategoryLength = 60;

    public IEnumerable<string> Validate(IReadOnlySet<string> questionIds)
    {
        string? NeedsAnswer(string? answer, string field) =>
            answer is null || !questionIds.Contains(answer) ? $"rule '{Id}': {field} must name a question" : null;

        if (Category is { } category && (string.IsNullOrWhiteSpace(category) || category.Length > MaxCategoryLength))
        {
            yield return $"rule '{Id}': category must be 1 to {MaxCategoryLength} characters";
        }

        if (MaxAgeDays is < 1 || MinQuality is < 0 or > 1 || MinAssurance is < 0)
        {
            yield return $"rule '{Id}': maxAgeDays must be positive, minQuality between 0 and 1, minAssurance not negative";
        }

        var problem = Kind switch
        {
            RuleKinds.EvidencePassed => Evidence is null || !Enum.TryParse<EvidenceKind>(Evidence, out _) ? $"rule '{Id}': unknown evidence kind" : null,
            RuleKinds.ChipVerified => null,
            RuleKinds.CheckClear => Check is not (CheckKinds.Screening or CheckKinds.Sltd) ? $"rule '{Id}': unknown check" : null,
            RuleKinds.ActivityPassed => !WorkflowActivities.All.Contains(Check ?? string.Empty) ? $"rule '{Id}': check must name an activity ({string.Join(", ", WorkflowActivities.All)})" : null,
            RuleKinds.FundsPerDay => NeedsAnswer(Answer, "answer") ?? NeedsAnswer(StayAnswer, "stayAnswer") ?? (MinPerDay is null ? $"rule '{Id}': minPerDay required" : null),
            RuleKinds.DocumentValidity => NeedsAnswer(Answer, "answer") ?? (MinMonths is null ? $"rule '{Id}': minMonths required" : null),
            RuleKinds.MaxStay => NeedsAnswer(Answer, "answer"),
            RuleKinds.NationalityIn => Values is not { Count: > 0 } ? $"rule '{Id}': values required" : null,
            RuleKinds.ProviderAccepted => Values is not { Count: > 0 } ? $"rule '{Id}': values (accepted processing locations) required"
                : Evidence is not null && !Enum.TryParse<EvidenceKind>(Evidence, out _) ? $"rule '{Id}': unknown evidence kind" : null,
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
    /// <summary>Kept as an alias of <see cref="Activity"/> for screening and SLTD (definitions published before activities).</summary>
    public const string ExternalCheck = "externalCheck";
    public const string Activity = "activity";
    public const string Policy = "policy";
    public const string Branch = "branch";
    public const string HumanTask = "humanTask";
    public const string AutoGrant = "autoGrant";
    public const string Timer = "timer";
    public const string WaitForEvent = "waitForEvent";
    public const string Parallel = "parallel";
    public const string End = "end";

    /// <summary>ADR-038: calls a named outbound connection of this node; the response sets facts for later steps.</summary>
    public const string Http = "http";

    /// <summary>ADR-038: sends the traveller a message through their home service, with the country's wording.</summary>
    public const string Notification = "notification";

    /// <summary>ADR-038: a published reusable block of this country, copied into the product version when it is submitted.</summary>
    public const string Block = "block";

    public static readonly IReadOnlyList<string> All = [Activity, Policy, Branch, HumanTask, AutoGrant, Timer, WaitForEvent, Parallel, Http, Notification, Block, End, ExternalCheck];

    /// <summary>Step types allowed inside a parallel branch: work that records results, and waits.</summary>
    public static readonly IReadOnlySet<string> InBranch = new HashSet<string>(StringComparer.Ordinal) { ExternalCheck, Activity, Timer, WaitForEvent, Http, Notification };
}

/// <summary>
/// Business activities a country places in its workflow (SRS v1.2 business activities). Each records
/// one result (passed, review, failed, or unavailable) that branch conditions and policy rules read.
/// </summary>
public static class WorkflowActivities
{
    public const string Screening = "screening";
    public const string Sltd = "sltd";

    /// <summary>The destination re-runs Passive Authentication on the disclosed SOD and DG1 (FR-ID-016).</summary>
    public const string ChipVerification = "chipVerification";

    /// <summary>The identity and biometric evidence in the package: every reported check passed.</summary>
    public const string IdentityEvidence = "identityEvidence";

    /// <summary>The financial assertions in the package are present and carry no validation issue.</summary>
    public const string FinancialEvidence = "financialEvidence";

    /// <summary>FR-PAY-012: the fee falls due here; the run waits for the payment to be confirmed.</summary>
    public const string Payment = "payment";

    /// <summary>
    /// ADR-034: the destination verifies the traveller itself with its own identity provider (chip, selfie with
    /// liveness against the chip photo). The traveller completes the provider's session; the run waits for its result.
    /// </summary>
    public const string DestinationIdentity = "destinationIdentity";

    /// <summary>
    /// ADR-035: after a grant, the traveller's home service puts this authorisation on the traveller's card (wallet
    /// card, and a physical print where the home country prints cards). Never waits; without a grant it is skipped.
    /// </summary>
    public const string CardIssuance = "cardIssuance";

    /// <summary>
    /// ADR-041: before a declared trip, the destination asks the issuer of the traveller's record (their home service)
    /// whether profile, travel document, identity evidence and card still stand. The run waits for the answer.
    /// </summary>
    public const string ConsultIssuer = "consultIssuer";

    /// <summary>ADR-049 decision 5: re-runs this country's risk matrix with everything the run knows so far. Never waits.</summary>
    public const string RiskAssessment = "riskAssessment";

    /// <summary>
    /// OP item 28: asks the traveller, through their home service, for the information named by an Additional information
    /// catalogue activity (ADR-071; officers ask for documents from the case). The run waits for the answer or the reply period.
    /// </summary>
    public const string RequestInformation = "requestInformation";

    public static readonly IReadOnlyList<string> All = [Screening, Sltd, ChipVerification, IdentityEvidence, FinancialEvidence, Payment, DestinationIdentity, CardIssuance, ConsultIssuer, RiskAssessment, RequestInformation];

    /// <summary>Activities that wait for something outside the run; they cannot sit in a parallel branch.</summary>
    public static bool Waits(string? activity) => activity is Payment or DestinationIdentity or ConsultIssuer or RequestInformation;

    /// <summary>ADR-041 decision 3: what a trip path may not do. A pre-travel check never decides, charges or issues.</summary>
    public static bool ForbiddenOnTrip(string? activity) => activity is Payment or DestinationIdentity or CardIssuance;
}

public static class ActivityResults
{
    public const string Passed = "passed";
    public const string Review = "review";
    public const string Failed = "failed";
    public const string Skipped = "skipped";
    public const string Requested = "requested";
}

/// <summary>Events the system raises itself; a country may not signal them by hand.</summary>
public static class SystemEvents
{
    public const string PaymentConfirmed = "paymentConfirmed";

    /// <summary>ADR-034: the destination's identity provider returned its result.</summary>
    public const string IdentityVerified = "identityVerified";

    /// <summary>ADR-041: the traveller's home service answered a consultIssuer request.</summary>
    public const string IssuerAnswered = "issuerAnswered";

    /// <summary>OP item 28: the traveller answered a request for information made by a requestInformation activity.</summary>
    public const string InformationProvided = "informationProvided";

    public static bool IsReserved(string name) => name is PaymentConfirmed or IdentityVerified or IssuerAnswered or InformationProvided;
}

public static class BranchConditions
{
    /// <summary>True when every finding of the latest assessment round is Satisfied.</summary>
    public const string AllSatisfied = "allSatisfied";

    /// <summary>True when the named activity's latest result is passed (screening and SLTD: clear).</summary>
    public const string ActivityPassed = "activityPassed";

    /// <summary>ADR-034: true when the applicant is a first-time visitor (vetting basis firstVisit).</summary>
    public const string FirstVisit = "firstVisit";
}

/// <summary>ADR-038 C5: one way out of a branch step; the first case whose condition matches is taken, else the step's Else.</summary>
public sealed record BranchCase(string Label, ConditionGroup Condition, string Next);

/// <summary>Decisions a human task may record (ADR-038 C6).</summary>
public static class HumanOutcomes
{
    public const string Grant = "grant";
    public const string Refuse = "refuse";
    public const string RequestInformation = "requestInformation";

    public static readonly IReadOnlyList<string> All = [Grant, Refuse, RequestInformation];
}

/// <summary>A decision the officer may take at a human task, optionally only when a condition holds.</summary>
public sealed record HumanOutcome(string Outcome, ConditionGroup? When = null);

/// <summary>
/// ADR-038: an HTTP call through a connection named in this node's configuration (base address, credentials and
/// allowed host live there, never in the definition). The body carries only the named facts; the response may set
/// a few text outputs read by JSON pointer.
/// </summary>
public sealed record HttpStepConfig(
    string Connection,
    string Method,
    string Path,
    IReadOnlyList<HttpField>? Body = null,
    IReadOnlyList<HttpOutput>? Outputs = null,
    IReadOnlyList<int>? SuccessCodes = null)
{
    public const int MaxFields = 20;
    public const int MaxOutputs = 10;
    public static readonly IReadOnlyList<string> Methods = ["GET", "POST", "PUT"];

    /// <summary>
    /// Facts an HTTP step may send. Personal data (names, date of birth, document, answers) may be sent too, but only
    /// to a connection approved to receive it (Ahmad 21 Dec 2026: internal systems such as a national register or the
    /// NCB); the runtime refuses the call otherwise.
    /// </summary>
    public static bool MaySend(string fact) => HttpFacts.IsPersonal(fact) || MaySendWithoutPersonalData(fact);

    /// <summary>The body fields that carry personal data; non-empty means the connection must allow it.</summary>
    public IReadOnlyList<HttpField> PersonalFields() => (Body ?? []).Where(f => HttpFacts.IsPersonal(f.Fact)).ToList();

    /// <summary>Case facts any connection may receive.</summary>
    public static bool MaySendWithoutPersonalData(string fact) =>
        fact is WorkflowFacts.Expedited or WorkflowFacts.Priority or WorkflowFacts.FirstVisit or WorkflowFacts.PartiallyVerified or WorkflowFacts.VettingBasis or WorkflowFacts.Nationality
            or WorkflowFacts.AllSatisfied or WorkflowFacts.FirstApproved or HttpFacts.ApplicationNumber or HttpFacts.ProductCode or HttpFacts.ProductVersion
        || fact.StartsWith(WorkflowFacts.ActivityPrefix, StringComparison.Ordinal)
        || fact.StartsWith(WorkflowFacts.FindingPrefix, StringComparison.Ordinal)
        || fact.StartsWith(WorkflowFacts.HttpPrefix, StringComparison.Ordinal)
        || fact.StartsWith(WorkflowFacts.InformationPrefix, StringComparison.Ordinal);
}

/// <summary>Facts that only HTTP steps send: references of the case, not of the person.</summary>
public static class HttpFacts
{
    public const string ApplicationNumber = "application.number";
    public const string ProductCode = "application.productCode";
    public const string ProductVersion = "application.productVersion";

    // Personal data: only a connection approved for it receives these.
    public const string GivenNames = "person.givenNames";
    public const string Surname = "person.surname";
    public const string DateOfBirth = "person.dateOfBirth";
    public const string DocumentNumber = "document.number";
    public const string DocumentType = "document.type";
    public const string DocumentIssuingCountry = "document.issuingCountry";
    public const string DocumentExpiresOn = "document.expiresOn";

    public static readonly IReadOnlyList<string> Personal = [GivenNames, Surname, DateOfBirth, DocumentNumber, DocumentType, DocumentIssuingCountry, DocumentExpiresOn];

    /// <summary>Personal fields and the traveller's answers.</summary>
    public static bool IsPersonal(string fact) => Personal.Contains(fact) || fact.StartsWith(WorkflowFacts.AnswerPrefix, StringComparison.Ordinal);

    /// <summary>Facts only HTTP steps read: case references and personal data, which conditions never see.</summary>
    public static bool IsHttpOnly(string fact) => fact is ApplicationNumber or ProductCode or ProductVersion || Personal.Contains(fact);
}

public sealed record HttpField(string Name, string Fact);

/// <summary>A response value kept as fact <c>http.{stepId}.{Name}</c>; <see cref="Path"/> is an RFC 6901 JSON pointer.</summary>
public sealed record HttpOutput(string Name, string Path);

/// <summary>ADR-038: a message to the traveller; only the notification placeholders may appear in it (FR-NOT-003).</summary>
/// <summary>
/// ADR-038, recipients by Ahmad 21 Dec 2026: the traveller (through their home service), this country's officers, or
/// both. Officers are the one who has claimed the case, or else every active account holding <see cref="OfficerRole"/>.
/// </summary>
public sealed record NotificationStepConfig(string Message, string? Recipients = null, string? OfficerRole = null)
{
    public const int MaxLength = 500;

    public const string Traveller = "traveller";
    public const string Officers = "officers";
    public const string Both = "both";
    public static readonly IReadOnlyList<string> RecipientValues = [Traveller, Officers, Both];

    public string To => Recipients ?? Traveller;

    public bool ToTraveller => To is Traveller or Both;

    public bool ToOfficers => To is Officers or Both;

    public IEnumerable<string> Problems()
    {
        if (string.IsNullOrWhiteSpace(Message) || Message.Length > MaxLength)
        {
            yield return $"a notification needs a message of at most {MaxLength} characters";
        }

        if (!RecipientValues.Contains(To))
        {
            yield return $"recipients must be one of {string.Join(", ", RecipientValues)}";
        }

        if (ToOfficers && (string.IsNullOrWhiteSpace(OfficerRole) || OfficerRole.Length > 64))
        {
            yield return "a notification to officers names the role told when nobody has claimed the case";
        }
    }
}

/// <summary>OP item 28: one document a Document activity or an officer asks for.</summary>
/// <param name="Code">Ahmad 23 December 2026: for an officer's request, the item of the documents lookup, or additional-1 to additional-5.</param>
/// <param name="Label">The item's label in every language it has, as it was when asked.</param>
public sealed record RequestedDocument(string Name, bool Required = true, string? Code = null, LocalText? Label = null);

/// <summary>
/// OP item 28: what a requestInformation activity asks the traveller (a Document or Additional information catalogue
/// activity): the question shown, how many days they have to answer, and the documents or form it names.
/// </summary>
public sealed record InformationStepConfig(string Question, int RespondWithinDays = 14, IReadOnlyList<RequestedDocument>? Documents = null, string? FormCode = null)
{
    public const int MaxQuestionLength = 1000;
    public const int MaxDocuments = 10;

    public IEnumerable<string> Problems()
    {
        if (string.IsNullOrWhiteSpace(Question) || Question.Length > MaxQuestionLength)
        {
            yield return $"the question is 1 to {MaxQuestionLength} characters";
        }

        if (RespondWithinDays is < 1 or > 30)
        {
            yield return "the reply period is 1 to 30 days";
        }

        if (Documents is { Count: > MaxDocuments } || Documents?.Any(d => string.IsNullOrWhiteSpace(d.Name) || d.Name.Length > 100) == true)
        {
            yield return $"at most {MaxDocuments} documents, each named in 1 to 100 characters";
        }
    }

    /// <summary>The text the traveller receives: the question, then the documents asked for.</summary>
    public string Text() => Documents is { Count: > 0 } docs
        ? $"{Question.Trim()} {string.Join("; ", docs.Select(d => d.Required ? d.Name.Trim() : $"{d.Name.Trim()} (optional)"))}."
        : Question.Trim();
}

/// <summary>
/// One workflow step. Which optional fields apply depends on <see cref="Type"/>: activity names
/// <see cref="Activity"/>; timer waits <see cref="Minutes"/>; waitForEvent waits for <see cref="Event"/>
/// and, with <see cref="TimeoutMinutes"/>, goes to <see cref="OnTimeout"/> when it does not come;
/// parallel runs <see cref="Branches"/> (first step ids) and continues at <see cref="Join"/> when all end.
/// </summary>
public sealed record WorkflowStep(
    string Id,
    string Type,
    string? Next = null,
    string? Check = null,
    string? When = null,
    string? Then = null,
    string? Else = null,
    string? Role = null,
    string? Activity = null,
    int? Minutes = null,
    string? Event = null,
    int? TimeoutMinutes = null,
    string? OnTimeout = null,
    IReadOnlyList<string>? Branches = null,
    string? Join = null,
    string? Name = null,
    string? Description = null,
    IReadOnlyList<BranchCase>? Cases = null,
    IReadOnlyList<HumanOutcome>? Outcomes = null,
    int? DueHours = null,
    HttpStepConfig? Http = null,
    NotificationStepConfig? Notification = null,
    string? Block = null,
    int? BlockVersion = null,
    int? ActivityVersion = null,
    InformationStepConfig? Request = null,
    IReadOnlyList<WorkflowStep>? Inline = null,
    string? RiskMatrix = null,
    int? RiskMatrixVersion = null,
    Assessments.RiskMatrixSettings? RiskSnapshot = null,
    bool FirstCheck = false)
{
    /// <summary>The activity this step runs: the activity name, or the check of a legacy externalCheck step.</summary>
    public string? ActivityName => Type == StepTypes.ExternalCheck ? Check : Activity;

    /// <summary>Every step this step can continue to.</summary>
    public IEnumerable<string?> Targets() => Type switch
    {
        StepTypes.Branch when Cases is { Count: > 0 } => [.. Cases.Select(c => (string?)c.Next), Else],
        StepTypes.Branch => [Then, Else],
        StepTypes.End => [],
        StepTypes.Parallel => [.. Branches ?? [], Join],
        StepTypes.WaitForEvent when TimeoutMinutes is not null => [Next, OnTimeout],
        // OP item 32: an auto-grant names where a case goes when not every finding is Satisfied.
        StepTypes.AutoGrant when Else is not null => [Next, Else],
        _ => [Next],
    };
}

/// <summary>A validation problem with a stable code (translated by the portal) and the step it concerns.</summary>
public sealed record WorkflowIssue(string Code, string? StepId, string Message);

public static class WorkflowIssueCodes
{
    public const string Empty = "empty";
    public const string DuplicateId = "duplicateId";
    public const string BadId = "badId";
    public const string UnknownTarget = "unknownTarget";
    public const string UnknownCheck = "unknownCheck";
    public const string UnknownActivity = "unknownActivity";
    public const string UnknownType = "unknownType";
    public const string Condition = "condition";
    public const string TooManyCases = "tooManyCases";
    public const string CaseLabel = "caseLabel";
    public const string RoleRequired = "roleRequired";
    public const string DueHours = "dueHours";
    public const string Outcome = "outcome";
    public const string Minutes = "minutes";
    public const string Event = "event";
    public const string Parallel = "parallel";
    public const string Http = "http";

    /// <summary>OP item 32: an auto-grant's fallback step is itself or its grant path.</summary>
    public const string AutoGrantFallback = "autoGrantFallback";
    public const string Notification = "notification";
    public const string Block = "block";
    public const string Text = "text";
    public const string Cycle = "cycle";
    public const string NoHumanTask = "noHumanTask";
    public const string Unreachable = "unreachable";
    public const string TripPath = "tripPath";
    public const string FirstCheck = "firstCheck";
}

/// <summary>
/// A workflow: steps run from the first in order of their links. The graph must be acyclic and every
/// path must end, so an instance always terminates. A parallel step starts its branches together; each
/// branch is a chain of activities and waits that ends at the parallel step's join.
/// <see cref="TripEntry"/> (ADR-041) names the first step of the trip path: a granted case's run is reopened there
/// when the traveller declares a trip. The trip path may not decide, charge, issue or start an identity session.
/// ADR-063 (walkthrough item 14): <see cref="TripAutoClear"/> answers "clear" for a clean trip path at once; false holds a
/// clean trip for an officer, who clears it or asks the traveller to act. A trip with problems never waits for an officer.
/// </summary>
public sealed record WorkflowDefinition(IReadOnlyList<WorkflowStep> Steps, string? TripEntry = null, bool TripAutoClear = true)
{
    public const int MaxWaitMinutes = 525_600;
    private static readonly System.Text.RegularExpressions.Regex EventName = new("^[a-zA-Z][a-zA-Z0-9]{0,63}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public WorkflowStep First => Steps[0];

    public WorkflowStep Get(string id) => Steps.FirstOrDefault(s => s.Id == id)
        ?? throw new InvalidOperationException($"Workflow has no step '{id}'.");

    public static bool IsEventName(string? name) => name is not null && EventName.IsMatch(name);

    public IReadOnlyList<string> Validate(IReadOnlyList<QuestionDefinition>? questions = null) => Issues(questions).Select(i => i.Message).ToList();

    /// <summary>
    /// Every problem that blocks submission (ADR-038 C4), with a stable code and the step it concerns, so the designer
    /// can show it on the canvas. Drafts may be saved with issues; submission is refused while any remain.
    /// </summary>
    public IReadOnlyList<WorkflowIssue> Issues(IReadOnlyList<QuestionDefinition>? questions = null)
    {
        var issues = new List<WorkflowIssue>();
        void Add(string code, string? stepId, string message) => issues.Add(new WorkflowIssue(code, stepId, message));
        if (Steps.Count == 0)
        {
            return [new WorkflowIssue(WorkflowIssueCodes.Empty, null, "workflow has no steps")];
        }

        var ids = Steps.Select(s => s.Id).ToList();
        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Count)
        {
            Add(WorkflowIssueCodes.DuplicateId, null, "workflow step ids must be unique");
        }

        foreach (var step in Steps.Where(s => !StepId.IsMatch(s.Id ?? string.Empty)))
        {
            Add(WorkflowIssueCodes.BadId, step.Id, $"step id '{step.Id}' must be letters, digits, '-', '_' or ':' (at most 64)");
        }

        var known = ids.ToHashSet(StringComparer.Ordinal);
        string? FactType(string field) => WorkflowFacts.TypeOf(field, this, questions);
        foreach (var step in Steps)
        {
            foreach (var target in step.Targets())
            {
                if (target is null || !known.Contains(target))
                {
                    Add(WorkflowIssueCodes.UnknownTarget, step.Id, $"step '{step.Id}' links to unknown step '{target}'");
                }
            }

            switch (step.Type)
            {
                case StepTypes.ExternalCheck when step.Check is not (CheckKinds.Screening or CheckKinds.Sltd):
                    Add(WorkflowIssueCodes.UnknownCheck, step.Id, $"step '{step.Id}': unknown check '{step.Check}'");
                    break;
                case StepTypes.Activity when step.Activity == WorkflowActivities.RequestInformation && (step.Request is null || step.Request.Problems().Any()):
                    Add(WorkflowIssueCodes.UnknownActivity, step.Id, $"step '{step.Id}': {(step.Request is null ? "a request for information needs its question" : string.Join("; ", step.Request.Problems()))}");
                    break;
                // ADR-069: only a risk assessment step names a matrix of the country's library, by its code.
                case StepTypes.Activity when step.RiskMatrix is not null && (step.Activity != WorkflowActivities.RiskAssessment || !Assessments.RiskMatrices.IsCode(step.RiskMatrix)):
                    Add(WorkflowIssueCodes.UnknownActivity, step.Id, step.Activity != WorkflowActivities.RiskAssessment
                        ? $"step '{step.Id}': only a risk assessment step names a risk matrix"
                        : $"step '{step.Id}': risk matrix code '{step.RiskMatrix}' is 2 to 40 capital letters, digits or '-', starting with a letter");
                    break;
                // OP item 28: an upper-case code names an activity of the country's catalogue, copied in when the version is submitted.
                case StepTypes.Activity when !WorkflowActivities.All.Contains(step.Activity ?? string.Empty) && !ActivityCatalogue.IsCatalogueCode(step.Activity):
                    Add(WorkflowIssueCodes.UnknownActivity, step.Id, $"step '{step.Id}': unknown activity '{step.Activity}' ({string.Join(", ", WorkflowActivities.All)})");
                    break;
                case StepTypes.Branch when step.Cases is { Count: > 0 }:
                    if (step.Cases.Count > 10)
                    {
                        Add(WorkflowIssueCodes.TooManyCases, step.Id, $"step '{step.Id}': a branch has at most 10 cases");
                    }

                    foreach (var (c, i) in step.Cases.Select((c, i) => (c, i)))
                    {
                        if (string.IsNullOrWhiteSpace(c.Label) || c.Label.Length > 80)
                        {
                            Add(WorkflowIssueCodes.CaseLabel, step.Id, $"step '{step.Id}': case {i + 1} needs a label of at most 80 characters");
                        }

                        foreach (var problem in ConditionEvaluator.Validate(c.Condition, FactType))
                        {
                            Add(WorkflowIssueCodes.Condition, step.Id, $"step '{step.Id}', case '{c.Label}': {problem}");
                        }
                    }

                    break;
                case StepTypes.Branch when step.When == BranchConditions.ActivityPassed && !WorkflowActivities.All.Contains(step.Activity ?? string.Empty):
                    Add(WorkflowIssueCodes.Condition, step.Id, $"step '{step.Id}': activityPassed needs an activity");
                    break;
                case StepTypes.Branch when step.When is not (BranchConditions.AllSatisfied or BranchConditions.ActivityPassed or BranchConditions.FirstVisit):
                    Add(WorkflowIssueCodes.Condition, step.Id, $"step '{step.Id}': unknown condition '{step.When}'");
                    break;
                case StepTypes.HumanTask:
                    if (string.IsNullOrWhiteSpace(step.Role))
                    {
                        Add(WorkflowIssueCodes.RoleRequired, step.Id, $"step '{step.Id}': role required");
                    }

                    if (step.DueHours is < 1 or > 8760)
                    {
                        Add(WorkflowIssueCodes.DueHours, step.Id, $"step '{step.Id}': dueHours must be between 1 and 8760");
                    }

                    foreach (var outcome in step.Outcomes ?? [])
                    {
                        if (!HumanOutcomes.All.Contains(outcome.Outcome))
                        {
                            Add(WorkflowIssueCodes.Outcome, step.Id, $"step '{step.Id}': unknown outcome '{outcome.Outcome}' ({string.Join(", ", HumanOutcomes.All)})");
                        }
                        else if (outcome.When is not null)
                        {
                            foreach (var problem in ConditionEvaluator.Validate(outcome.When, FactType))
                            {
                                Add(WorkflowIssueCodes.Condition, step.Id, $"step '{step.Id}', outcome '{outcome.Outcome}': {problem}");
                            }
                        }
                    }

                    if (step.Outcomes is { Count: > 0 } && (step.Outcomes.Select(o => o.Outcome).Distinct().Count() != step.Outcomes.Count || !step.Outcomes.Any(o => o.Outcome == HumanOutcomes.Grant && o.When is null) && !step.Outcomes.Any(o => o.Outcome == HumanOutcomes.Refuse && o.When is null)))
                    {
                        Add(WorkflowIssueCodes.Outcome, step.Id, $"step '{step.Id}': outcomes are listed once each, and grant or refuse must be allowed without a condition so the officer can always decide");
                    }

                    break;
                case StepTypes.Timer when step.Minutes is null or < 1 or > MaxWaitMinutes:
                    Add(WorkflowIssueCodes.Minutes, step.Id, $"step '{step.Id}': minutes must be between 1 and {MaxWaitMinutes}");
                    break;
                case StepTypes.WaitForEvent when !IsEventName(step.Event) || SystemEvents.IsReserved(step.Event!):
                    Add(WorkflowIssueCodes.Event, step.Id, $"step '{step.Id}': event must be a name of letters and digits, not a system event");
                    break;
                case StepTypes.WaitForEvent when step.TimeoutMinutes is < 1 or > MaxWaitMinutes:
                    Add(WorkflowIssueCodes.Minutes, step.Id, $"step '{step.Id}': timeoutMinutes must be between 1 and {MaxWaitMinutes}");
                    break;
                case StepTypes.WaitForEvent when step.OnTimeout is not null && step.TimeoutMinutes is null:
                    Add(WorkflowIssueCodes.Minutes, step.Id, $"step '{step.Id}': onTimeout needs timeoutMinutes");
                    break;
                case StepTypes.Parallel when step.Branches is not { Count: >= 2 } || step.Branches.Distinct(StringComparer.Ordinal).Count() != step.Branches.Count:
                    Add(WorkflowIssueCodes.Parallel, step.Id, $"step '{step.Id}': a parallel step needs at least two distinct branches");
                    break;
                case StepTypes.Http:
                    foreach (var problem in ValidateHttp(step, FactType))
                    {
                        Add(WorkflowIssueCodes.Http, step.Id, $"step '{step.Id}': {problem}");
                    }

                    break;
                case StepTypes.Notification when step.Notification is null:
                    Add(WorkflowIssueCodes.Notification, step.Id, $"step '{step.Id}': a notification needs a message of at most {NotificationStepConfig.MaxLength} characters");
                    break;
                case StepTypes.Notification:
                    foreach (var problem in step.Notification.Problems())
                    {
                        Add(WorkflowIssueCodes.Notification, step.Id, $"step '{step.Id}': {problem}");
                    }

                    break;
                // OP item 29: a one-off block holds its own steps inside the workflow instead of naming a published block.
                case StepTypes.Block when step.Inline is { } inline:
                    foreach (var problem in WorkflowBlocks.Validate(inline))
                    {
                        Add(WorkflowIssueCodes.Block, step.Id, $"step '{step.Id}' (one-off block): {problem}");
                    }

                    break;
                case StepTypes.Block when string.IsNullOrWhiteSpace(step.Block) || step.BlockVersion is null or < 1:
                    Add(WorkflowIssueCodes.Block, step.Id, $"step '{step.Id}': a block step names a published block and its version");
                    break;
                case StepTypes.AutoGrant when step.Else is { } fallback && (fallback == step.Id || fallback == step.Next):
                    Add(WorkflowIssueCodes.AutoGrantFallback, step.Id, $"step '{step.Id}': the fallback for a case that is not granted automatically must be another step than the grant path");
                    break;
                case StepTypes.ExternalCheck or StepTypes.Activity or StepTypes.Policy or StepTypes.Branch or StepTypes.HumanTask or StepTypes.AutoGrant
                    or StepTypes.Timer or StepTypes.WaitForEvent or StepTypes.Parallel or StepTypes.End or StepTypes.Notification or StepTypes.Block:
                    break;
                default:
                    Add(WorkflowIssueCodes.UnknownType, step.Id, $"step '{step.Id}': unknown type '{step.Type}'");
                    break;
            }

            if (step.Name is { Length: > 80 } || step.Description is { Length: > 500 })
            {
                Add(WorkflowIssueCodes.Text, step.Id, $"step '{step.Id}': name is at most 80 characters and description at most 500");
            }
        }

        if (issues.Count == 0)
        {
            foreach (var problem in ValidateParallel())
            {
                Add(WorkflowIssueCodes.Parallel, null, problem);
            }
        }

        if (TripEntry is not null)
        {
            if (!known.Contains(TripEntry) || TripEntry == First.Id)
            {
                Add(WorkflowIssueCodes.TripPath, TripEntry, $"tripEntry '{TripEntry}' must name a step other than the first");
            }
            else if (issues.Count == 0)
            {
                foreach (var id in TripPath())
                {
                    var step = Get(id);
                    if (step.Type is StepTypes.HumanTask or StepTypes.AutoGrant || WorkflowActivities.ForbiddenOnTrip(step.ActivityName))
                    {
                        Add(WorkflowIssueCodes.TripPath, id, $"step '{id}' is on the trip path: a pre-travel check may not grant, refuse, open an officer task, take payment, issue a card or start an identity session");
                    }
                }
            }
        }

        var marked = Steps.Where(s => s.FirstCheck).ToList();
        if (marked.Count > 1)
        {
            Add(WorkflowIssueCodes.FirstCheck, marked[1].Id, "only one step can be the first check");
        }
        else if (marked.Count == 1 && issues.Count == 0 && !WorkflowRerun.CanStartAt(this, marked[0].Id))
        {
            Add(WorkflowIssueCodes.FirstCheck, marked[0].Id, $"step '{marked[0].Id}' cannot be the first check: it is a check on the application's own path, outside a parallel step");
        }

        if (issues.Count == 0 && HasCycle())
        {
            Add(WorkflowIssueCodes.Cycle, null, "workflow must not contain cycles");
        }

        if (issues.Count == 0 && !Steps.Any(s => s.Type == StepTypes.HumanTask))
        {
            Add(WorkflowIssueCodes.NoHumanTask, null, "workflow needs a humanTask step: automated processing may never refuse, so a human path is required");
        }

        if (issues.Count == 0)
        {
            foreach (var orphan in Unreachable())
            {
                Add(WorkflowIssueCodes.Unreachable, orphan, $"step '{orphan}' cannot be reached from the first step or the trip entry");
            }
        }

        return issues;
    }

    private static readonly System.Text.RegularExpressions.Regex StepId = new("^[A-Za-z0-9_:-]{1,64}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex OutputName = new("^[A-Za-z][A-Za-z0-9]{0,31}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static IEnumerable<string> ValidateHttp(WorkflowStep step, Func<string, string?> factType)
    {
        if (step.Http is not { } http)
        {
            yield return "an HTTP step needs a connection, method and path";
            yield break;
        }

        if (string.IsNullOrWhiteSpace(http.Connection))
        {
            yield return "connection is required";
        }

        if (!HttpStepConfig.Methods.Contains(http.Method))
        {
            yield return $"method must be one of {string.Join(", ", HttpStepConfig.Methods)}";
        }

        // A relative path only: the host comes from the connection, so a definition can never point elsewhere.
        if (string.IsNullOrWhiteSpace(http.Path) || !http.Path.StartsWith('/') || http.Path.StartsWith("//", StringComparison.Ordinal) || http.Path.Contains("://", StringComparison.Ordinal) || http.Path.Contains("..", StringComparison.Ordinal) || http.Path.Length > 200)
        {
            yield return "path must be a relative path starting with '/' (at most 200 characters, no '..')";
        }

        if ((http.Body?.Count ?? 0) > HttpStepConfig.MaxFields || (http.Outputs?.Count ?? 0) > HttpStepConfig.MaxOutputs)
        {
            yield return $"at most {HttpStepConfig.MaxFields} body fields and {HttpStepConfig.MaxOutputs} outputs";
        }

        foreach (var field in http.Body ?? [])
        {
            if (!OutputName.IsMatch(field.Name ?? string.Empty))
            {
                yield return $"body field name '{field.Name}' must be letters and digits";
            }

            if (!HttpStepConfig.MaySend(field.Fact) || (!HttpFacts.IsHttpOnly(field.Fact) && factType(field.Fact) is null))
            {
                yield return $"'{field.Fact}' is not a fact this step can send";
            }
        }

        foreach (var output in http.Outputs ?? [])
        {
            if (!OutputName.IsMatch(output.Name ?? string.Empty) || output.Name is "status" or "result")
            {
                yield return $"output name '{output.Name}' must be letters and digits, not status or result";
            }

            if (string.IsNullOrEmpty(output.Path) || !output.Path.StartsWith('/') || output.Path.Length > 200)
            {
                yield return $"output '{output.Name}' needs a JSON pointer such as /decision";
            }
        }

        if (http.SuccessCodes is { } codes && codes.Any(c => c is < 200 or > 299))
        {
            yield return "success codes are 2xx codes";
        }
    }

    /// <summary>ADR-041: every step reachable from <see cref="TripEntry"/>; empty without one.</summary>
    public IReadOnlySet<string> TripPath() => TripEntry is null ? new HashSet<string>() : Walk(TripEntry, join: string.Empty);

    /// <summary>ADR-071: every step the application run reaches from the first step.</summary>
    public IReadOnlySet<string> ApplicationPath() => Steps.Count == 0 ? new HashSet<string>() : Walk(First.Id, join: string.Empty);

    private IEnumerable<string> Unreachable()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>(TripEntry is null ? [First.Id] : [First.Id, TripEntry]);
        while (pending.Count > 0)
        {
            var id = pending.Pop();
            if (!seen.Add(id))
            {
                continue;
            }

            foreach (var target in Get(id).Targets().OfType<string>())
            {
                pending.Push(target);
            }
        }

        return Steps.Select(s => s.Id).Where(id => !seen.Contains(id));
    }

    /// <summary>The steps of each branch of a parallel step, by parallel step id then branch start.</summary>
    public IReadOnlyDictionary<string, IReadOnlySet<string>> BranchSteps()
    {
        var result = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (var parallel in Steps.Where(s => s.Type == StepTypes.Parallel))
        {
            foreach (var start in parallel.Branches!)
            {
                result[start] = Walk(start, parallel.Join!);
            }
        }

        return result;
    }

    private HashSet<string> Walk(string start, string join)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>([start]);
        while (pending.Count > 0 && seen.Count <= Steps.Count)
        {
            var id = pending.Pop();
            if (id == join || !seen.Add(id))
            {
                continue;
            }

            foreach (var target in Get(id).Targets().OfType<string>())
            {
                pending.Push(target);
            }
        }

        return seen;
    }

    private IEnumerable<string> ValidateParallel()
    {
        var owner = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var parallel in Steps.Where(s => s.Type == StepTypes.Parallel))
        {
            foreach (var start in parallel.Branches!)
            {
                foreach (var id in Walk(start, parallel.Join!))
                {
                    var step = Get(id);
                    if (!StepTypes.InBranch.Contains(step.Type) || (step.Type == StepTypes.Activity && WorkflowActivities.Waits(step.Activity)))
                    {
                        yield return $"step '{id}' in a branch of '{parallel.Id}': only activities (not payment or destination identity), timers and waits may run in parallel, and each branch must reach the join '{parallel.Join}'";
                    }

                    if (!owner.TryAdd(id, $"{parallel.Id}/{start}") && owner[id] != $"{parallel.Id}/{start}")
                    {
                        yield return $"step '{id}' belongs to more than one parallel branch";
                    }
                }
            }
        }

        // Nothing outside a branch may jump into one: a branch is entered only from its parallel step.
        foreach (var step in Steps.Where(s => s.Type != StepTypes.Parallel))
        {
            owner.TryGetValue(step.Id, out var from);
            foreach (var target in step.Targets().OfType<string>())
            {
                if (owner.TryGetValue(target, out var into) && into != from)
                {
                    yield return $"step '{step.Id}' links into a parallel branch at '{target}'";
                }
            }
        }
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
            if (Get(id).Targets().OfType<string>().Any(Visit))
            {
                return true;
            }

            state[id] = 2;
            return false;
        }

        return Visit(First.Id) || (TripEntry is not null && Visit(TripEntry));
    }
}
