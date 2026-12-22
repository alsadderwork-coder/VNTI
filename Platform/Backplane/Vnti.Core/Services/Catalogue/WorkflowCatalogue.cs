namespace Vnti.Core.Services.Catalogue;

/// <summary>A name in the two portal languages.</summary>
public sealed record LocalisedText(string En, string Ar);

/// <summary>What the designer shows for a step type (ADR-038 C0). Behaviour stays in code; this is description only.</summary>
public sealed record StepTypeDescriptor(string Code, string Category, string Icon, string Tone, LocalisedText Name, LocalisedText Description, bool Waits, bool InParallel, IReadOnlyList<string> Fields);

/// <summary>What the designer shows for a business activity, and the results a condition can test.</summary>
public sealed record ActivityDescriptor(string Code, string Icon, LocalisedText Name, LocalisedText Description, IReadOnlyList<string> Results, bool Waits, bool InParallel);

/// <summary>A fact a condition can read, with its type and, for choices, the allowed values.</summary>
public sealed record FactDescriptor(string Field, string Type, string Source, LocalisedText Name, IReadOnlyList<string>? Values = null);

public sealed record WorkflowCatalogueView(
    IReadOnlyList<StepTypeDescriptor> StepTypes,
    IReadOnlyList<ActivityDescriptor> Activities,
    IReadOnlyList<FactDescriptor> Facts,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Operators,
    IReadOnlyList<string> Outcomes,
    IReadOnlyList<string> HttpMethods,
    IReadOnlyList<string> SendableFacts,
    IReadOnlyList<ActivityCatalogueEntry>? CountryActivities = null,
    IReadOnlyList<Assessments.RiskMatrixEntry>? RiskMatrices = null,
    IReadOnlyList<FactDescriptor>? PersonalFacts = null);

/// <summary>
/// The step and activity catalogue (ADR-038 C0, after AMAN's component catalogue). The source of truth for what
/// exists is still <see cref="StepTypes"/> and <see cref="WorkflowActivities"/>; an architecture test fails when
/// one of them has no descriptor here.
/// </summary>
public static class WorkflowCatalogue
{
    public const string CategoryFlow = "flow";
    public const string CategoryWork = "work";
    public const string CategoryDecision = "decision";
    public const string CategoryWait = "wait";
    public const string CategoryIntegration = "integration";

    public static readonly IReadOnlyList<StepTypeDescriptor> Steps =
    [
        new(StepTypes.Activity, CategoryWork, "activity", "primary", new("Activity", "نشاط"), new("Runs one business activity and records its result.", "ينفّذ نشاطاً واحداً ويسجّل نتيجته."), false, true, ["activity", "next"]),
        new(StepTypes.Policy, CategoryDecision, "policy", "info", new("Policy evaluation", "تقييم السياسة"), new("Evaluates the product's rules into per-dimension findings. No score.", "يقيّم قواعد المنتج إلى نتائج لكل بُعد، دون درجة."), false, false, ["next"]),
        new(StepTypes.Branch, CategoryDecision, "branch", "warning", new("Condition", "شرط"), new("Takes the first case whose condition matches, else the default path.", "يأخذ أول حالة يتحقق شرطها، وإلا المسار الافتراضي."), false, false, ["cases", "else"]),
        new(StepTypes.HumanTask, CategoryDecision, "human", "success", new("Officer review", "مراجعة الضابط"), new("Opens a task for an officer, who records an allowed decision.", "يفتح مهمة لضابط يسجّل قراراً مسموحاً."), true, false, ["role", "outcomes", "dueHours", "next"]),
        new(StepTypes.AutoGrant, CategoryDecision, "grant", "success", new("Automatic grant", "منح تلقائي"), new("Grants when every finding is Satisfied; otherwise routes to an officer. Never refuses.", "يمنح عندما تكون جميع النتائج مستوفاة، وإلا يحوّل إلى ضابط. لا يرفض أبداً."), false, false, ["next"]),
        new(StepTypes.Timer, CategoryWait, "timer", "muted", new("Timer", "مؤقّت"), new("Waits for a number of minutes.", "ينتظر عدداً من الدقائق."), true, true, ["minutes", "next"]),
        new(StepTypes.WaitForEvent, CategoryWait, "wait", "muted", new("Wait for event", "انتظار حدث"), new("Waits until an officer or the system signals the named event, with an optional timeout.", "ينتظر حتى يُرسل ضابط أو النظام الحدث المسمّى، مع مهلة اختيارية."), true, true, ["event", "timeoutMinutes", "onTimeout", "next"]),
        new(StepTypes.Parallel, CategoryFlow, "parallel", "info", new("Parallel", "متوازٍ"), new("Starts branches together and continues at the join when all have finished.", "يبدأ الفروع معاً ويتابع عند نقطة الالتقاء بعد انتهائها."), false, false, ["branches", "join"]),
        new(StepTypes.Http, CategoryIntegration, "http", "primary", new("HTTP request", "طلب HTTP"), new("Calls a named connection of this country; the response sets facts.", "يستدعي اتصالاً مسمّى لهذه الدولة، وتحدد الاستجابة حقائق."), false, true, ["http", "next"]),
        new(StepTypes.Notification, CategoryIntegration, "notification", "info", new("Notify traveller", "إشعار المسافر"), new("Sends the traveller a message through their home service.", "يرسل للمسافر رسالة عبر خدمة بلده."), false, true, ["notification", "next"]),
        new(StepTypes.Block, CategoryFlow, "block", "muted", new("Block", "كتلة"), new("A published reusable block, copied in when the version is submitted.", "كتلة منشورة قابلة لإعادة الاستخدام، تُنسخ عند تقديم الإصدار."), false, false, ["block", "blockVersion", "next"]),
        new(StepTypes.End, CategoryFlow, "end", "muted", new("End", "نهاية"), new("The run ends here.", "ينتهي التشغيل هنا."), false, false, []),
        new(StepTypes.ExternalCheck, CategoryWork, "activity", "primary", new("Check (legacy)", "فحص (قديم)"), new("Older form of the screening and SLTD activities.", "صيغة قديمة لنشاطي الفحص الأمني وقاعدة الوثائق المفقودة."), false, true, ["check", "next"]),
    ];

    public static readonly IReadOnlyList<ActivityDescriptor> Activities =
    [
        new(WorkflowActivities.Screening, "screening", new("Watchlist screening", "الفحص مقابل قوائم المراقبة"), new("Screens the applicant against this country's lists.", "يفحص المتقدّم مقابل قوائم هذه الدولة."), ["clear", "possibleMatch", "match", "unavailable"], false, true),
        new(WorkflowActivities.Sltd, "document", new("Lost and stolen documents", "الوثائق المفقودة والمسروقة"), new("Checks the passport against SLTD through the national bureau.", "يتحقق من الجواز مقابل قاعدة SLTD عبر المكتب الوطني."), ["clear", "possibleMatch", "match", "unavailable"], false, true),
        new(WorkflowActivities.ChipVerification, "chip", new("Chip verification", "التحقق من الشريحة"), new("Re-runs Passive Authentication on the disclosed chip data.", "يعيد المصادقة السلبية على بيانات الشريحة المفصح عنها."), [ActivityResults.Passed, ActivityResults.Review, ActivityResults.Failed], false, true),
        new(WorkflowActivities.IdentityEvidence, "identity", new("Identity evidence", "أدلة الهوية"), new("Every reported identity and biometric check passed.", "اجتياز جميع فحوص الهوية والقياسات الحيوية المبلغ عنها."), [ActivityResults.Passed, ActivityResults.Review], false, true),
        new(WorkflowActivities.FinancialEvidence, "finance", new("Financial evidence", "الأدلة المالية"), new("Financial assertions are present and carry no validation issue.", "الإقرارات المالية موجودة وخالية من مشكلات التحقق."), [ActivityResults.Passed, ActivityResults.Review], false, true),
        new(WorkflowActivities.Payment, "payment", new("Payment", "الدفع"), new("The fee falls due; the run waits for the payment.", "يستحق الرسم؛ وينتظر التشغيل الدفع."), [ActivityResults.Passed], true, false),
        new(WorkflowActivities.DestinationIdentity, "face", new("Destination identity check", "تحقق الوجهة من الهوية"), new("The traveller completes this country's identity session (chip, selfie, liveness).", "يكمل المسافر جلسة التحقق من الهوية لهذه الدولة (الشريحة، صورة ذاتية، الحيوية)."), [ActivityResults.Passed, ActivityResults.Review, ActivityResults.Failed, "unavailable"], true, false),
        new(WorkflowActivities.CardIssuance, "card", new("Card issuance", "إصدار البطاقة"), new("After a grant, the home service puts the authorisation on the traveller's card.", "بعد المنح، تضيف خدمة البلد الأم التفويض إلى بطاقة المسافر."), [ActivityResults.Requested, ActivityResults.Skipped, "unavailable"], false, true),
        new(WorkflowActivities.RiskAssessment, "risk", new("Risk assessment", "تقييم المخاطر"), new("Runs this country's risk matrix again with what the run knows now; branch on risk level.", "يعيد تشغيل مصفوفة المخاطر لهذه الدولة بما يعرفه التشغيل الآن؛ ويمكن التفرع حسب مستوى المخاطر."), [ActivityResults.Passed], false, true),
        new(WorkflowActivities.RequestInformation, "file", new("Request information", "طلب معلومات"), new("Asks the traveller to fill in the form an Additional information activity names; the run waits for the answer or the reply period. Officers ask for documents from a claimed case.", "يطلب من المسافر تعبئة النموذج الذي يحدده نشاط معلومات إضافية؛ وينتظر التشغيل الرد أو انقضاء مهلته. يطلب الموظفون الوثائق من حالة مستلمة."), [ActivityResults.Passed, ActivityResults.Failed], true, false),
        new(WorkflowActivities.ConsultIssuer, "issuer", new("Consult issuer", "استشارة جهة الإصدار"), new("Before a trip, asks the traveller's home country whether profile, passport, identity evidence and card still stand.", "قبل الرحلة، يسأل بلد المسافر الأم إن كانت بيانات الملف والجواز وأدلة الهوية والبطاقة لا تزال سارية."), [ActivityResults.Passed, ActivityResults.Review, ActivityResults.Failed, "unavailable"], true, false),
    ];

    /// <summary>The facts a condition can use in this definition: static ones, one per activity and dimension, the product's questions and HTTP outputs.</summary>
    public static IReadOnlyList<FactDescriptor> FactsFor(WorkflowDefinition? workflow, IReadOnlyList<Messaging.QuestionDefinition>? questions, Func<string, string?>? categoryOf = null)
    {
        var facts = new List<FactDescriptor>
        {
            new(WorkflowFacts.FirstVisit, FactTypes.Boolean, "applicant", new("Applicant is a first-time visitor", "المتقدم زائر لأول مرة")),
            new(WorkflowFacts.PartiallyVerified, FactTypes.Boolean, "applicant", new("Applicant is partially verified (not yet confirmed in person)", "المتقدم موثق جزئياً (لم يُؤكَّد حضورياً بعد)")),
            new(WorkflowFacts.VettingBasis, FactTypes.Choice, "applicant", new("Vetting basis", "أساس التدقيق"), WorkflowFacts.VettingValues),
            new(WorkflowFacts.Nationality, FactTypes.Text, "applicant", new("Nationality (ICAO code)", "الجنسية (رمز إيكاو)")),
            new(WorkflowFacts.ApplicantAge, FactTypes.Number, "applicant", new("Age in years (at receipt; at arrival on a trip)", "العمر بالسنوات (عند الاستلام؛ عند الوصول في الرحلة)")),
            new(WorkflowFacts.PassportExpiresOn, FactTypes.Text, "applicant", new("Passport expiry date (YYYY-MM-DD)", "تاريخ انتهاء الجواز (YYYY-MM-DD)")),
            new(WorkflowFacts.PassportMonthsValidLeft, FactTypes.Number, "applicant", new("Passport: whole months of validity left (at receipt; at arrival on a trip)", "الجواز: الأشهر الكاملة المتبقية من الصلاحية (عند الاستلام؛ عند الوصول في الرحلة)")),
            new(WorkflowFacts.Expedited, FactTypes.Boolean, "application", new("Expedited processing paid", "مدفوع للمعالجة المستعجلة")),
            new(WorkflowFacts.Priority, FactTypes.Boolean, "application", new("Priority application", "طلب ذو أولوية")),
            new(WorkflowFacts.FirstApproved, FactTypes.Boolean, "application", new("Approved first by the home or primary country", "وافقت عليه دولة الموطن أو الدولة الأولى أولاً")),
            new(WorkflowFacts.AllSatisfied, FactTypes.Boolean, "assessment", new("Every finding Satisfied", "جميع النتائج مستوفاة")),
            new(WorkflowFacts.RiskLevel, FactTypes.Choice, "risk", new("Risk level (this country only)", "مستوى المخاطر (لهذه الدولة فقط)"), Assessments.RiskLevels.All),
            new(WorkflowFacts.RiskLikelihood, FactTypes.Number, "risk", new("Risk likelihood (1 to 5)", "احتمال المخاطر (1 إلى 5)")),
            new(WorkflowFacts.RiskSeverity, FactTypes.Number, "risk", new("Risk severity (1 to 5)", "شدة المخاطر (1 إلى 5)")),
            new(WorkflowFacts.RiskMatrix, FactTypes.Text, "risk", new("Risk matrix used (DEFAULT or its code)", "مصفوفة المخاطر المستخدمة (DEFAULT أو رمزها)")),
            new(WorkflowFacts.TripMode, FactTypes.Choice, "trip", new("Trip: mode of travel", "الرحلة: وسيلة السفر"), WorkflowFacts.TripModes),
            new(WorkflowFacts.TripDaysToArrival, FactTypes.Number, "trip", new("Trip: days until arrival", "الرحلة: الأيام حتى الوصول")),
            new(WorkflowFacts.TripPurpose, FactTypes.Text, "trip", new("Trip: purpose code", "الرحلة: رمز الغرض")),
            new(WorkflowFacts.TripStayDays, FactTypes.Number, "trip", new("Trip: days of stay", "الرحلة: أيام الإقامة")),
            new(WorkflowFacts.TripIdentityRechecked, FactTypes.Boolean, "trip", new("Trip: identity re-checked", "الرحلة: أُعيد التحقق من الهوية")),
            new(WorkflowFacts.TripEntryRightType, FactTypes.Text, "trip", new("Trip: entry right type (empty when none)", "الرحلة: نوع حق الدخول (فارغ إن لم يوجد)")),
            new(WorkflowFacts.TripEntriesLeft, FactTypes.Number, "trip", new("Trip: entries left on the entry right (999 unlimited)", "الرحلة: مرات الدخول المتبقية (999 غير محدود)")),
            new(WorkflowFacts.TripEvisaReference, FactTypes.Text, "trip", new("Trip: the country's eVisa reference", "الرحلة: مرجع التأشيرة الإلكترونية للدولة")),
            new(WorkflowFacts.PreviouslyRefused, FactTypes.Boolean, "history", new("Refused by this country before", "رفضته هذه الدولة سابقاً")),
            new(WorkflowFacts.PreviouslyGranted, FactTypes.Boolean, "history", new("Granted by this country before", "منحته هذه الدولة سابقاً")),
            new(WorkflowFacts.PreviousRefusals, FactTypes.Number, "history", new("Number of earlier refusals by this country", "عدد مرات الرفض السابقة من هذه الدولة")),
            new(WorkflowFacts.PreviouslyRevoked, FactTypes.Boolean, "history", new("An earlier authorisation of this country was revoked", "أُلغي تفويض سابق من هذه الدولة")),
        };

        facts.AddRange(Activities.Select(a => new FactDescriptor(WorkflowFacts.ActivityPrefix + a.Code, FactTypes.Choice, "activity", a.Name, a.Results)));
        facts.AddRange(Enum.GetNames<Vnti.Core.Domain.Enums.AssessmentDimension>().Select(d => new FactDescriptor(WorkflowFacts.FindingPrefix + d, FactTypes.Choice, "finding", DimensionName(d), WorkflowFacts.FindingValues)));
        foreach (var q in questions ?? [])
        {
            var field = WorkflowFacts.AnswerPrefix + q.Id;
            facts.Add(new FactDescriptor(field, WorkflowFacts.TypeOf(field, workflow ?? new WorkflowDefinition([]), questions) ?? FactTypes.Text, "answer", new(q.Label, q.Label)));
        }

        // ADR-071: country activities are known by code in a design; their category says which facts they will set.
        foreach (var step in workflow?.Steps.Where(s => s.Type == StepTypes.Activity) ?? [])
        {
            var category = step.Activity == WorkflowActivities.RequestInformation ? ActivityCatalogue.AdditionalInformation
                : ActivityCatalogue.IsCatalogueCode(step.Activity) ? categoryOf?.Invoke(step.Activity!) : null;
            var label = step.Name ?? step.Id;
            if (category is ActivityCatalogue.AdditionalInformation or ActivityCatalogue.Document)
            {
                facts.Add(new FactDescriptor($"{WorkflowFacts.InformationPrefix}{step.Id}.result", FactTypes.Choice, "activity", new($"{label}: answered", $"{label}: تمت الإجابة"), [ActivityResults.Passed, ActivityResults.Failed]));
            }
            else if (category is ActivityCatalogue.Http)
            {
                facts.Add(new FactDescriptor($"{WorkflowFacts.HttpPrefix}{step.Id}.status", FactTypes.Number, "http", new($"{label}: HTTP status", $"{label}: حالة HTTP")));
                facts.Add(new FactDescriptor($"{WorkflowFacts.HttpPrefix}{step.Id}.result", FactTypes.Choice, "http", new($"{label}: result", $"{label}: النتيجة"), [ActivityResults.Passed, ActivityResults.Failed, "unavailable"]));
            }
        }

        foreach (var step in workflow?.Steps.Where(s => s.Type == StepTypes.Http) ?? [])
        {
            var label = step.Name ?? step.Id;
            facts.Add(new FactDescriptor($"{WorkflowFacts.HttpPrefix}{step.Id}.status", FactTypes.Number, "http", new($"{label}: HTTP status", $"{label}: حالة HTTP")));
            facts.Add(new FactDescriptor($"{WorkflowFacts.HttpPrefix}{step.Id}.result", FactTypes.Choice, "http", new($"{label}: result", $"{label}: النتيجة"), [ActivityResults.Passed, ActivityResults.Failed, "unavailable"]));
            foreach (var output in step.Http?.Outputs ?? [])
            {
                facts.Add(new FactDescriptor($"{WorkflowFacts.HttpPrefix}{step.Id}.{output.Name}", FactTypes.Text, "http", new($"{label}: {output.Name}", $"{label}: {output.Name}")));
            }
        }

        return facts;
    }

    public static WorkflowCatalogueView View(WorkflowDefinition? workflow = null, IReadOnlyList<Messaging.QuestionDefinition>? questions = null, Func<string, string?>? categoryOf = null) => new(
        Steps,
        Activities,
        FactsFor(workflow, questions, categoryOf),
        new Dictionary<string, IReadOnlyList<string>>
        {
            [FactTypes.Boolean] = ConditionOperators.For(FactTypes.Boolean),
            [FactTypes.Number] = ConditionOperators.For(FactTypes.Number),
            [FactTypes.Text] = ConditionOperators.For(FactTypes.Text),
            [FactTypes.Choice] = ConditionOperators.For(FactTypes.Choice),
        },
        HumanOutcomes.All,
        HttpStepConfig.Methods,
        [HttpFacts.ApplicationNumber, HttpFacts.ProductCode, HttpFacts.ProductVersion],
        PersonalFacts: PersonalFacts);

    /// <summary>Personal data an HTTP step may send to a connection approved for it (Ahmad 21 Dec 2026).</summary>
    public static readonly IReadOnlyList<FactDescriptor> PersonalFacts =
    [
        new(HttpFacts.GivenNames, FactTypes.Text, "person", new("Given names", "الأسماء الأولى")),
        new(HttpFacts.Surname, FactTypes.Text, "person", new("Surname", "اسم العائلة")),
        new(HttpFacts.DateOfBirth, FactTypes.Text, "person", new("Date of birth (YYYY-MM-DD)", "تاريخ الميلاد (YYYY-MM-DD)")),
        new(HttpFacts.DocumentNumber, FactTypes.Text, "person", new("Passport number", "رقم الجواز")),
        new(HttpFacts.DocumentType, FactTypes.Text, "person", new("Document type", "نوع الوثيقة")),
        new(HttpFacts.DocumentIssuingCountry, FactTypes.Text, "person", new("Issuing country (ICAO code)", "دولة الإصدار (رمز إيكاو)")),
        new(HttpFacts.DocumentExpiresOn, FactTypes.Text, "person", new("Passport expiry date (YYYY-MM-DD)", "تاريخ انتهاء الجواز (YYYY-MM-DD)")),
    ];

    private static LocalisedText DimensionName(string dimension) => dimension switch
    {
        nameof(Vnti.Core.Domain.Enums.AssessmentDimension.Identity) => new("Finding: identity", "النتيجة: الهوية"),
        nameof(Vnti.Core.Domain.Enums.AssessmentDimension.Biometric) => new("Finding: biometric", "النتيجة: القياسات الحيوية"),
        nameof(Vnti.Core.Domain.Enums.AssessmentDimension.SecurityCompliance) => new("Finding: security and compliance", "النتيجة: الأمن والامتثال"),
        nameof(Vnti.Core.Domain.Enums.AssessmentDimension.Financial) => new("Finding: financial", "النتيجة: المالية"),
        nameof(Vnti.Core.Domain.Enums.AssessmentDimension.ImmigrationTravel) => new("Finding: immigration and travel", "النتيجة: الهجرة والسفر"),
        _ => new(dimension, dimension),
    };
}
