namespace Vnti.Core.Services.Security;

/// <summary>Permission catalogue. Names are stable API.</summary>
public static class Permissions
{
    public const string AuditRead = "audit.read";

    /// <summary>Manage staff accounts of the same deployment (FR-ADM-001, FR-ADM-002). Not traveller accounts.</summary>
    public const string UsersManage = "users.manage";

    // Traveller (home)
    public const string ProfileSelf = "profile.self";

    // ADR-073: the operator's own staff (operator deployment only).
    public const string OperatorPaymentsRead = "operator.payments.read";
    public const string OperatorSettlementManage = "operator.settlement.manage";
    public const string OperatorContentManage = "operator.content.manage";

    // Platform staff (home)
    public const string PlatformStaff = "platform.staff";
    public const string DuplicateReview = "dedup.review";
    public const string TrustStoreManage = "trust-store.manage";

    /// <summary>ADR-057: pull CSCA material from PKD sources or upload PKD files. What a person brings in is in use at once (ADR-097); activating what a scheduled pull found needs <see cref="TrustStoreManage"/>.</summary>
    public const string TrustStoreSync = "trust-store.sync";
    public const string DataRequestsDecide = "data-requests.decide";

    /// <summary>OP item 16: the profile holders' trip clearance requests, status only (home side of <see cref="ProfilesTrips"/>).</summary>
    public const string TripsRead = "trips.read";

    // ADR-052: citizen profile work, held by the country's staff accounts (node) and honoured by the same country's home
    // service, which maps each one to its own permission (CountryStaffPermissions). Separate from the node's own codes, so
    // node audit or staff rights never open the citizen profile store.
    public const string ProfilesDuplicates = "profiles.duplicates";
    public const string ProfilesDataRequests = "profiles.data-requests";
    public const string ProfilesTrustStore = "profiles.trust-store";
    public const string ProfilesPkdSync = "profiles.pkd-sync";
    public const string ProfilesAudit = "profiles.audit";
    public const string ProfilesIntegrations = "profiles.integrations";

    /// <summary>OP item 16: see the trip clearance requests of this country's profile holders to every destination (status only), audited.</summary>
    public const string ProfilesTrips = "profiles.trips";

    // Officers (node)
    /// <summary>ADR-095: see the cases of foreign applicants. The country's own citizens have <see cref="CitizensRead"/>.</summary>
    public const string ApplicationsRead = "applications.read";

    /// <summary>ADR-095: decide the cases of foreign applicants.</summary>
    public const string ApplicationsDecide = "applications.decide";

    /// <summary>ADR-095: see the cases of this country's own citizens (home country approval).</summary>
    public const string CitizensRead = "citizens.read";

    /// <summary>ADR-095: decide the cases of this country's own citizens.</summary>
    public const string CitizensDecide = "citizens.decide";

    /// <summary>OP items 7, 15: reassign or release any officer's claim and resolve screening hits on a case one does not hold.</summary>
    public const string ApplicationsSupervise = "applications.supervise";
    public const string AuthorisationsManage = "authorisations.manage";
    public const string ProductsManage = "products.manage";
    public const string VerifiersManage = "verifiers.manage";
    public const string NotificationsManage = "notifications.manage";
    public const string ReportsRead = "reports.read";
    public const string CrossBorderRequest = "cross-border.request";
    public const string CrossBorderDecide = "cross-border.decide";

    /// <summary>Propose and approve adapter settings (FR-ADM-001); dual control needs two holders.</summary>
    public const string IntegrationsManage = "integrations.manage";

    /// <summary>OP item 26: propose and approve the outbound connections workflow HTTP steps use; approval needs a second holder.</summary>
    public const string ConnectionsManage = "connections.manage";

    // Relying parties (node)
    public const string VerifyAuthorisation = "authorisations.verify";

    /// <summary>ADR-039: edit staff roles and give a person a time-bound exception to their role.</summary>
    public const string RolesManage = "roles.manage";

    /// <summary>ADR-039: draft and activate portal settings versions (branding, case handling); activation needs a second holder.</summary>
    public const string SettingsManage = "settings.manage";

    /// <summary>ADR-039: create, approve, suspend and rotate integration clients; approval needs a second holder.</summary>
    public const string IntegrationClientsManage = "integration-clients.manage";

    /// <summary>ADR-092: run the checks of a case again (it replaced the return to a step and the termination of ADR-045).</summary>
    public const string WorkflowControl = "workflow.control";

    // What another member country may send (ADR-047). Held by integration clients of member countries only, never by staff
    // or outside systems. ExchangeRules says which message types each one covers.
    public const string ExchangeApplications = "exchange.applications";
    public const string ExchangeStatus = "exchange.status";
    public const string ExchangeCards = "exchange.cards";
    public const string ExchangeAuthorisations = "exchange.authorisations";
    public const string ExchangeDataRequests = "exchange.data-requests";
    public const string ExchangeTrips = "exchange.trips";
    public const string ExchangeCatalogue = "exchange.catalogue";
    public const string ExchangeDisclosures = "exchange.disclosures";

    /// <summary>
    /// ADR-095: whether the permissions held open an action that asks for <paramref name="required"/>. An address for case work
    /// opens for either kind of case; which cases the person then sees is decided by <c>CaseAccess</c>.
    /// </summary>
    public static bool Opens(string required, Func<string, bool> holds) => holds(required)
        || (required == ApplicationsRead && holds(CitizensRead))
        || (required == ApplicationsDecide && holds(CitizensDecide));
}

/// <summary>Roles and the permissions they carry. A role belongs to one kind of account.</summary>
public static class Roles
{
    public const string Traveller = "traveller";
    public const string PlatformReviewer = "platform-reviewer";
    public const string PlatformAdmin = "platform-admin";
    public const string Officer = "officer";
    public const string Supervisor = "supervisor";
    public const string CountryAdmin = "country-admin";

    /// <summary>ADR-052: citizen profile reviewer (duplicates, identity continuity, data requests, profile audit).</summary>
    public const string ProfileReviewer = "profile-reviewer";

    /// <summary>ADR-052: citizen profile administrator (CSCA trust store, profile adapters, profile audit).</summary>
    public const string ProfileAdmin = "profile-admin";

    /// <summary>
    /// Technical administrator (Ahmad, 18 Dec 2026): every permission a staff account of the country can hold, that is
    /// the union of the other node staff roles. Not the relying-party (verifier) or member-country exchange permissions,
    /// which belong to other kinds of account. Dual control still needs a second person.
    /// </summary>
    public const string TechnicalAdmin = "technical-admin";
    public const string Verifier = "verifier";

    /// <summary>ADR-073: the operator's staff roles.</summary>
    public const string OperatorAdmin = "operator-admin";
    public const string OperatorFinance = "operator-finance";
    public const string OperatorContent = "operator-content";

    /// <summary>ADR-073: the roles an operator staff account may hold.</summary>
    public static readonly IReadOnlyList<string> Operator = [OperatorAdmin, OperatorFinance, OperatorContent];

    private static readonly Dictionary<string, string[]> Grants = new(StringComparer.Ordinal)
    {
        [Traveller] = [Permissions.ProfileSelf],
        [PlatformReviewer] = [Permissions.PlatformStaff, Permissions.DuplicateReview, Permissions.DataRequestsDecide, Permissions.AuditRead, Permissions.TripsRead],
        [PlatformAdmin] = [Permissions.PlatformStaff, Permissions.TrustStoreManage, Permissions.TrustStoreSync, Permissions.UsersManage, Permissions.AuditRead, Permissions.RolesManage, Permissions.SettingsManage],
        [Officer] = [Permissions.ApplicationsRead, Permissions.ApplicationsDecide, Permissions.CitizensRead, Permissions.CitizensDecide, Permissions.WorkflowControl, Permissions.CrossBorderRequest],
        [Supervisor] =
        [
            Permissions.ApplicationsRead, Permissions.ApplicationsDecide, Permissions.CitizensRead, Permissions.CitizensDecide, Permissions.ApplicationsSupervise, Permissions.AuthorisationsManage,
            Permissions.ProductsManage, Permissions.VerifiersManage, Permissions.NotificationsManage, Permissions.AuditRead, Permissions.ReportsRead,
            Permissions.CrossBorderRequest, Permissions.CrossBorderDecide, Permissions.IntegrationsManage,
            Permissions.WorkflowControl,
        ],
        // Administers the country deployment without reading case content (FR-ADM-001).
        [CountryAdmin] = [Permissions.UsersManage, Permissions.ProductsManage, Permissions.VerifiersManage, Permissions.NotificationsManage, Permissions.AuditRead, Permissions.ReportsRead, Permissions.IntegrationsManage, Permissions.ConnectionsManage, Permissions.RolesManage, Permissions.SettingsManage, Permissions.IntegrationClientsManage],
        [Verifier] = [Permissions.VerifyAuthorisation],
        [ProfileReviewer] = [Permissions.ProfilesDuplicates, Permissions.ProfilesDataRequests, Permissions.ProfilesAudit, Permissions.ProfilesTrips],
        [OperatorAdmin] = [Permissions.OperatorPaymentsRead, Permissions.OperatorSettlementManage, Permissions.OperatorContentManage, Permissions.AuditRead],
        [OperatorFinance] = [Permissions.OperatorPaymentsRead, Permissions.OperatorSettlementManage],
        [OperatorContent] = [Permissions.OperatorContentManage],
        [ProfileAdmin] = [Permissions.ProfilesTrustStore, Permissions.ProfilesPkdSync, Permissions.ProfilesIntegrations, Permissions.ProfilesAudit],
    };

    static Roles()
    {
        Grants[TechnicalAdmin] = [.. new[] { Officer, Supervisor, CountryAdmin, ProfileReviewer, ProfileAdmin }.SelectMany(r => Grants[r]).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Roles a staff administrator may assign in a deployment of this kind.</summary>
    public static IReadOnlyList<string> StaffRolesFor(bool platform) =>
        platform ? [PlatformReviewer, PlatformAdmin] : [Officer, Supervisor, CountryAdmin, ProfileReviewer, ProfileAdmin, TechnicalAdmin];

    /// <summary>The administrator role of a deployment; at least one active holder must remain.</summary>
    public static string AdminRoleFor(bool platform) => platform ? PlatformAdmin : CountryAdmin;

    public static IReadOnlyList<string> PermissionsOf(string role) =>
        Grants.TryGetValue(role, out var permissions) ? permissions : [];

    public static bool Exists(string role) => Grants.ContainsKey(role);

    /// <summary>ADR-039: the role of accounts that sign in as an integration client.</summary>
    public const string Integration = "integration";

    /// <summary>Built-in staff roles and their English and Arabic names (ADR-039 seeds).</summary>
    public static readonly IReadOnlyDictionary<string, (string En, string Ar, string Description)> BuiltIn = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal)
    {
        [PlatformReviewer] = ("Platform reviewer", "مراجع المنصة", "Reviews data requests and continuity cases."),
        [PlatformAdmin] = ("Platform administrator", "مدير المنصة", "Administers platform staff, roles and the trust store."),
        [Officer] = ("Officer", "ضابط", "Reviews and decides applications."),
        [Supervisor] = ("Supervisor", "مشرف", "Decides applications, designs workflows and products, handles country requests."),
        [CountryAdmin] = ("Country administrator", "مدير الدولة", "Administers staff, roles, settings and integrations without reading case content."),
        [ProfileReviewer] = ("Citizen profile reviewer", "مراجع ملفات المواطنين", "Reviews possible duplicates, identity continuity and data requests of this country's travellers."),
        [ProfileAdmin] = ("Citizen profile administrator", "مدير ملفات المواطنين", "Manages the CSCA trust store and the profile service adapters."),
        [TechnicalAdmin] = ("Technical administrator", "المدير التقني", "Holds every staff permission of the country: cases, services, workflows, users, roles, settings, integrations and citizen profiles."),
    };
}

/// <summary>A permission as the role editor and the integration client editor show it (ADR-039, ADR-047).</summary>
/// <param name="IntegrationAssignable">May be given to an outside system.</param>
/// <param name="CountryAssignable">May be given to a member country. Never together with a staff or outside-system permission.</param>
public sealed record PermissionDescriptor(string Code, string Module, string En, string Ar, bool Node, bool Home, bool IntegrationAssignable, bool CountryAssignable = false);

public sealed record PermissionModuleDescriptor(string Code, string En, string Ar, IReadOnlyList<PermissionDescriptor> Permissions);

/// <summary>
/// The permission catalogue grouped into modules, with the deployments each permission applies to. The source of
/// truth for which permissions exist stays the constants in <see cref="Permissions"/>; a unit test fails when one has
/// no descriptor here.
/// </summary>
public static class PermissionCatalogue
{
    public static readonly IReadOnlyList<PermissionDescriptor> All =
    [
        new(Permissions.ApplicationsRead, "cases", "Foreign applicants: see cases", "المتقدمون الأجانب: عرض الحالات", true, false, true),
        new(Permissions.ApplicationsDecide, "cases", "Foreign applicants: decide cases", "المتقدمون الأجانب: البت في الحالات", true, false, false),
        new(Permissions.CitizensRead, "cases", "Our citizens: see cases", "مواطنونا: عرض الحالات", true, false, true),
        new(Permissions.CitizensDecide, "cases", "Our citizens: decide cases", "مواطنونا: البت في الحالات", true, false, false),
        new(Permissions.ApplicationsSupervise, "cases", "Reassign or release any claim", "إعادة إسناد أي طلب أو تحريره", true, false, false),
        new(Permissions.WorkflowControl, "cases", "Run the checks of a case again", "إعادة إجراء فحوصات الحالة", true, false, false),
        new(Permissions.AuthorisationsManage, "cases", "Suspend, reinstate and revoke approvals, and confirm an officer's request", "إيقاف الموافقات وإعادتها وإلغاؤها، وتأكيد طلب الضابط", true, false, false),
        new(Permissions.CrossBorderRequest, "cases", "Send country requests", "إرسال طلبات للدول", true, false, false),
        new(Permissions.CrossBorderDecide, "cases", "Decide country requests", "البت في طلبات الدول", true, false, false),
        new(Permissions.ProductsManage, "workflow", "Design products and workflows", "تصميم المنتجات وسير العمل", true, false, false),
        new(Permissions.VerifiersManage, "configuration", "Manage verifiers", "إدارة جهات التحقق", true, false, false),
        new(Permissions.NotificationsManage, "configuration", "Manage notification wording", "إدارة نصوص الإشعارات", true, false, false),
        new(Permissions.ConnectionsManage, "configuration", "Manage workflow connections (approval by a second person)", "إدارة اتصالات سير العمل (يعتمدها شخص آخر)", true, false, false),
        new(Permissions.IntegrationsManage, "configuration", "Manage adapters", "إدارة المحولات", true, false, false),
        new(Permissions.SettingsManage, "configuration", "Manage portal settings", "إدارة إعدادات البوابة", true, true, false),
        new(Permissions.UsersManage, "access", "Manage staff accounts", "إدارة حسابات الموظفين", true, true, false),
        new(Permissions.RolesManage, "access", "Manage roles and exceptions", "إدارة الأدوار والاستثناءات", true, true, false),
        new(Permissions.IntegrationClientsManage, "access", "Manage integration clients", "إدارة عملاء التكامل", true, false, false),
        new(Permissions.AuditRead, "oversight", "Read the audit trail", "قراءة سجل التدقيق", true, true, false),
        new(Permissions.ReportsRead, "oversight", "Read reports and dashboards", "قراءة التقارير ولوحات المعلومات", true, false, true),
        new(Permissions.VerifyAuthorisation, "oversight", "Verify authorisations (relying party)", "التحقق من التصاريح (جهة معتمدة)", true, false, true),
        new(Permissions.PlatformStaff, "platform", "Platform staff area", "منطقة موظفي المنصة", false, true, false),
        new(Permissions.DuplicateReview, "platform", "Review continuity cases", "مراجعة حالات الاستمرارية", false, true, false),
        new(Permissions.TrustStoreManage, "platform", "Manage the trust store", "إدارة مخزن الثقة", false, true, false),
        new(Permissions.TrustStoreSync, "platform", "Pull and upload PKD material", "سحب ورفع مواد PKD", false, true, false),
        new(Permissions.DataRequestsDecide, "platform", "Decide data requests", "البت في طلبات البيانات", false, true, false),
        new(Permissions.TripsRead, "platform", "See profile holders' trip clearance requests (status only)", "عرض طلبات تصاريح رحلات أصحاب الملفات (الحالة فقط)", false, true, false),
        new(Permissions.ProfilesDuplicates, "profiles", "Review possible duplicates and identity continuity", "مراجعة التكرار واستمرارية الهوية", true, false, false),
        new(Permissions.ProfilesDataRequests, "profiles", "Decide travellers' data requests", "البت في طلبات بيانات المسافرين", true, false, false),
        new(Permissions.ProfilesTrustStore, "profiles", "Manage the CSCA trust store", "إدارة مخزن شهادات CSCA", true, false, false),
        new(Permissions.ProfilesPkdSync, "profiles", "Pull and upload PKD certificates (used at once, without a second person)", "سحب ورفع شهادات PKD (تُستخدم فورًا دون شخص ثانٍ)", true, false, false),
        new(Permissions.ProfilesAudit, "profiles", "Read the citizen profile audit chains", "قراءة سلاسل تدقيق الملفات", true, false, false),
        new(Permissions.ProfilesTrips, "profiles", "See this country's travellers' trip clearance requests (status only, audited)", "عرض طلبات تصاريح رحلات مسافري الدولة (الحالة فقط، مع التدقيق)", true, false, false),
        new(Permissions.ProfilesIntegrations, "profiles", "See the profile service adapters", "عرض محولات خدمة الملفات", true, false, false),
        new(Permissions.ExchangeApplications, "exchange-applications", "Send applications and applicants' replies", "إرسال الطلبات وردود مقدميها", false, false, false, true),
        new(Permissions.ExchangeStatus, "exchange-applications", "Send status changes and first entries", "إرسال تغييرات الحالة وأول دخول", false, false, false, true),
        new(Permissions.ExchangeCards, "exchange-applications", "Add a grant to a traveller's card", "إضافة تصريح إلى بطاقة المسافر", false, false, false, true),
        new(Permissions.ExchangeAuthorisations, "exchange-authorisations", "Report document, employer and device changes", "الإبلاغ عن تغيّر الوثيقة أو جهة العمل أو الجهاز", false, false, false, true),
        new(Permissions.ExchangeDataRequests, "exchange-requests", "Send and answer information requests", "إرسال طلبات المعلومات والرد عليها", false, false, false, true),
        new(Permissions.ExchangeTrips, "exchange-trips", "Send trips, check results and issuer questions", "إرسال الرحلات ونتائج الفحص وأسئلة جهة الإصدار", false, false, false, true),
        new(Permissions.ExchangeCatalogue, "exchange-publications", "Publish products, carrier rules and country profile", "نشر المنتجات وقواعد الناقلين وملف الدولة", false, false, false, true),
        new(Permissions.ExchangeDisclosures, "exchange-publications", "Report who received a traveller's data", "الإبلاغ عمّن استلم بيانات المسافر", false, false, false, true),
    ];

    private static readonly (string Code, string En, string Ar)[] ModuleNames =
    [
        ("cases", "Cases", "الحالات"),
        ("workflow", "Workflow", "سير العمل"),
        ("configuration", "Configuration", "الإعدادات"),
        ("access", "Access control", "التحكم بالوصول"),
        ("oversight", "Oversight", "الرقابة"),
        ("platform", "Platform", "المنصة"),
        ("profiles", "Citizen profiles", "ملفات المواطنين"),
        ("exchange-applications", "Applications", "الطلبات"),
        ("exchange-authorisations", "Authorisations", "التصاريح"),
        ("exchange-requests", "Information requests", "طلبات المعلومات"),
        ("exchange-trips", "Trips", "الرحلات"),
        ("exchange-publications", "Publications", "المنشورات"),
    ];

    /// <summary>Not editable through roles: traveller self-service.</summary>
    // ADR-073: the operator's permissions belong to the operator service's own roles, never to a country's role editor.
    public static readonly IReadOnlySet<string> NotAssignable = new HashSet<string>(StringComparer.Ordinal)
    {
        Permissions.ProfileSelf, Permissions.OperatorPaymentsRead, Permissions.OperatorSettlementManage, Permissions.OperatorContentManage,
    };

    public static IReadOnlyList<PermissionModuleDescriptor> Modules(bool platform) => Grouped(p => platform ? p.Home : p.Node);

    /// <summary>What an integration client may be given, by module: a member country's permissions or an outside system's (ADR-047).</summary>
    public static IReadOnlyList<PermissionModuleDescriptor> ClientModules(bool memberCountry) => Grouped(p => memberCountry ? p.CountryAssignable : p.IntegrationAssignable);

    private static List<PermissionModuleDescriptor> Grouped(Func<PermissionDescriptor, bool> include) =>
        ModuleNames.Select(m => new PermissionModuleDescriptor(m.Code, m.En, m.Ar, All.Where(p => p.Module == m.Code && include(p)).ToList()))
            .Where(m => m.Permissions.Count > 0).ToList();

    public static bool AppliesTo(string permission, bool platform) => All.Any(p => p.Code == permission && (platform ? p.Home : p.Node));

    public static bool IntegrationAssignable(string permission) => All.Any(p => p.Code == permission && p.IntegrationAssignable);

    /// <summary>ADR-047: what one member country may grant another. Never case access, so no country can read another's cases.</summary>
    public static bool CountryAssignable(string permission) => All.Any(p => p.Code == permission && p.CountryAssignable);

    /// <summary>Permissions an administrator role always keeps, so nobody can lock the deployment out of its own administration.</summary>
    public static readonly IReadOnlyList<string> AdminFloor = [Permissions.UsersManage, Permissions.RolesManage];
}

/// <summary>Claim names in VNTI access tokens (ADR-020).</summary>
public static class VntiClaims
{
    public const string Country = "ctry";
    public const string Role = "role";
    public const string Permission = "perm";
    public const string ClaimSet = "claimset";
}

/// <summary>
/// ADR-052: what a staff token of the same country's node may do at the home service. Each node permission maps to
/// the home permission its endpoints check; every other permission in the token is dropped.
/// </summary>
public static class CountryStaffPermissions
{
    public static readonly IReadOnlyDictionary<string, string[]> ToHome = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [Permissions.ProfilesDuplicates] = [Permissions.DuplicateReview],
        [Permissions.ProfilesDataRequests] = [Permissions.DataRequestsDecide],
        [Permissions.ProfilesTrustStore] = [Permissions.TrustStoreManage],
        [Permissions.ProfilesPkdSync] = [Permissions.TrustStoreSync],
        [Permissions.ProfilesAudit] = [Permissions.AuditRead],
        [Permissions.ProfilesTrips] = [Permissions.TripsRead],
        [Permissions.ProfilesIntegrations] = [Permissions.PlatformStaff],
    };

    public static IReadOnlyList<string> Map(IEnumerable<string> nodePermissions) =>
        nodePermissions.SelectMany(p => ToHome.TryGetValue(p, out var home) ? home : []).Distinct(StringComparer.Ordinal).ToList();
}
