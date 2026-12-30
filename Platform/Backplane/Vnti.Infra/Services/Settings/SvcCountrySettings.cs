using System.Text.Json;
using System.Text.RegularExpressions;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Caching;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Audit;
using ZiggyCreatures.Caching.Fusion;

namespace Vnti.Infra.Services.Settings;

/// <summary>How the deployment's portals look (ADR-039, after AMAN's branding preference). Colours are #rrggbb.</summary>
public sealed record BrandingSettings(
    string? Title = null,
    string? TitleAr = null,
    string? Slogan = null,
    string? SloganAr = null,
    string? Primary = null,
    string? Accent = null,
    string? Sidebar = null,
    string? LoginBackdrop = null,
    string? Logo = null)
{
    /// <summary>OP item 1: copied from case handling when branding is served, so portals know the country's local day; not stored here.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? TimeZone { get; init; }
}

/// <summary>
/// Defaults for officer work that a country may tune without a release: the review due time when a human task sets
/// none, and the reply time of an information request when the officer gives none.
/// </summary>
/// <param name="DecisionReasons">ADR-063 (walkthrough item 13): the reasons an officer picks from when deciding; null keeps <see cref="DecisionReason.Defaults"/>.</param>
/// <param name="TimeZone">OP item 1: IANA zone of the country; list date ranges are its local days. Null or unknown: UTC.</param>
/// <param name="ClaimIdleHours">Before ADR-092 the release time was in hours. Read once from settings written then; see <see cref="ClaimReleaseMinutes"/>.</param>
/// <param name="ScreeningWorkflow">OP item 11: code of the workflow that screens every application on receipt, before officer review; null: none.</param>
/// <param name="RequestResponseDays">OP item 18: days this country aims to answer another member's request in; overdue is flagged on both sides.</param>
/// <param name="LegalBases">OP item 13: the legal bases an officer picks from when asking another member (EN/AR); null keeps the defaults.</param>
/// <param name="StatusReasons">OP item 22: the reasons a supervisor picks from to suspend, revoke or reinstate an authorisation; null keeps the defaults.</param>
/// <param name="ClaimIdleMinutes">ADR-092: a claim with no activity for this many minutes is released; 0 turns it off; null: never set.</param>
/// <param name="AfterApproval">ADR-094: who may suspend, reinstate and revoke an approval, and which of it needs a supervisor.</param>
/// <param name="PreselectGrantReason">ADR-092: "Grant" opens with the reason "All requirements are met" chosen, when nothing on the case speaks against it.</param>
public sealed record CaseHandlingSettings(
    int? DefaultDueHours = null,
    int RfiDefaultDays = 14,
    IReadOnlyList<DecisionReason>? DecisionReasons = null,
    string? TimeZone = null,
    int? ClaimIdleHours = 8,
    string? ScreeningWorkflow = null,
    int RequestResponseDays = 10,
    IReadOnlyList<CodedLabel>? LegalBases = null,
    IReadOnlyList<StatusReason>? StatusReasons = null,
    int? ClaimIdleMinutes = null,
    AfterApprovalSettings? AfterApproval = null,
    bool PreselectGrantReason = true)
{
    public const int DefaultClaimMinutes = 30;
    private const int FormerDefaultClaimHours = 8;

    /// <summary>
    /// ADR-092: minutes without activity after which a claim is released; 0: never. Settings from before keep the hours a
    /// country chose; the old default of 8 hours becomes the new default.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int ClaimReleaseMinutes => ClaimIdleMinutes ?? (ClaimIdleHours is not { } hours ? 0 : hours == FormerDefaultClaimHours ? DefaultClaimMinutes : hours * 60);

    [System.Text.Json.Serialization.JsonIgnore]
    public AfterApprovalSettings AfterApprovalRules => AfterApproval ?? new AfterApprovalSettings();


    public IReadOnlyList<DecisionReason> Reasons => DecisionReasons is { Count: > 0 } list ? list : DecisionReason.Defaults;

    public IReadOnlyList<CodedLabel> LegalBasisList => LegalBases is { Count: > 0 } list ? list : CodedLabel.DefaultLegalBases;

    public IReadOnlyList<StatusReason> StatusReasonList => StatusReasons is { Count: > 0 } list ? list : StatusReason.Defaults;

    public TimeZoneInfo Zone => Vnti.Core.Services.Common.DateRange.Zone(TimeZone);
}

/// <summary>
/// ADR-094: what an officer (may decide applications) and a supervisor (manages authorisations) may do with an approval.
/// Each value is one of <see cref="NotAllowed"/>, <see cref="NeedsApproval"/> and <see cref="AtOnce"/>; a supervisor is never "not allowed".
/// </summary>
public sealed record AfterApprovalSettings(
    string OfficerSuspend = AfterApprovalSettings.AtOnce,
    string OfficerReinstate = AfterApprovalSettings.NotAllowed,
    string OfficerRevoke = AfterApprovalSettings.NeedsApproval,
    string SupervisorSuspend = AfterApprovalSettings.AtOnce,
    string SupervisorReinstate = AfterApprovalSettings.AtOnce,
    string SupervisorRevoke = AfterApprovalSettings.AtOnce)
{
    public const string NotAllowed = "not-allowed";
    public const string NeedsApproval = "needs-approval";
    public const string AtOnce = "at-once";

    /// <summary>The rule for an action (a <see cref="StatusReason"/> action code) of an officer or a supervisor.</summary>
    public string For(string action, bool supervisor) => action switch
    {
        StatusReason.Suspend => supervisor ? SupervisorSuspend : OfficerSuspend,
        StatusReason.Reinstate => supervisor ? SupervisorReinstate : OfficerReinstate,
        StatusReason.Revoke => supervisor ? SupervisorRevoke : OfficerRevoke,
        _ => NotAllowed,
    };

    public IEnumerable<string> Problems()
    {
        if (new[] { OfficerSuspend, OfficerReinstate, OfficerRevoke }.Any(v => v is not (NotAllowed or NeedsApproval or AtOnce)))
        {
            yield return "after an approval, an officer's rule is not-allowed, needs-approval or at-once";
        }

        if (new[] { SupervisorSuspend, SupervisorReinstate, SupervisorRevoke }.Any(v => v is not (NeedsApproval or AtOnce)))
        {
            yield return "after an approval, a supervisor's rule is needs-approval or at-once";
        }
    }
}

/// <summary>ADR-093: how this country handles a trip it is asked to clear.</summary>
/// <param name="Workflow">The published workflow block every trip runs; null: the trip path of the service the traveller was approved under.</param>
/// <param name="AutoClear">Whether a trip without a finding is cleared without an officer; null: as the service's workflow says.</param>
/// <param name="AskFines">Whether this country's own national system is asked for unpaid fines when a trip arrives.</param>
/// <param name="FinesConnection">The named connection (Workflow > Connections) of that national system; it must be approved for personal data.</param>
public sealed record TripSettings(string? Workflow = null, bool? AutoClear = null, bool AskFines = false, string? FinesConnection = null)
{
    public IEnumerable<string> Problems()
    {
        if (Workflow is { Length: > 60 } || FinesConnection is { Length: > 60 })
        {
            yield return "trip workflow and fines connection are at most 60 characters";
        }

        if (AskFines && string.IsNullOrWhiteSpace(FinesConnection))
        {
            yield return "choose the connection that answers about unpaid fines";
        }
    }
}

/// <summary>A country-managed lookup entry: a stable code and its label in each language (OP items 13, 22).</summary>
public sealed record CodedLabel(string Code, LocalText Label)
{
    public const int MaxEntries = 50;

    public static readonly IReadOnlyList<CodedLabel> DefaultLegalBases =
    [
        new("border-security", LocalText.Of(("en", "Border security cooperation agreement"), ("ar", "اتفاقية التعاون في أمن الحدود"))),
        new("immigration-cooperation", LocalText.Of(("en", "Immigration cooperation memorandum"), ("ar", "مذكرة التعاون في شؤون الهجرة"))),
        new("traveller-consent", LocalText.Of(("en", "The traveller's consent given with the application"), ("ar", "موافقة المسافر المقدمة مع الطلب"))),
    ];

    public static IEnumerable<string> Validate(string what, IEnumerable<CodedLabel>? entries)
    {
        var list = entries?.ToList();
        if (list is null || list.Count == 0)
        {
            yield break;
        }

        if (list.Count > MaxEntries)
        {
            yield return $"at most {MaxEntries} {what}";
        }

        if (list.Select(r => r.Code).Distinct(StringComparer.Ordinal).Count() != list.Count)
        {
            yield return $"{what} codes must be unique";
        }

        foreach (var entry in list)
        {
            if (string.IsNullOrWhiteSpace(entry.Code) || entry.Code.Length > 40 || !entry.Code.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'))
            {
                yield return $"{what} '{entry.Code}': code is 1 to 40 lowercase letters, digits or '-'";
            }

            if (entry.Label is null || !entry.Label.TryGetValue("en", out var en) || string.IsNullOrWhiteSpace(en)
                || entry.Label.Count > 10 || entry.Label.Values.Any(v => v is null || v.Length > 200))
            {
                yield return $"{what} '{entry.Code}': an English label and at most 10 languages of 200 characters";
            }
        }
    }
}

/// <summary>OP item 22: a reason for an authorisation status change; <paramref name="Actions"/> lists suspend, revoke and/or reinstate.</summary>
public sealed record StatusReason(string Code, IReadOnlyList<string> Actions, LocalText Label)
{
    public const string Suspend = "suspend";
    public const string Revoke = "revoke";
    public const string Reinstate = "reinstate";

    public static readonly IReadOnlyList<StatusReason> Defaults =
    [
        new("new-information", [Suspend, Revoke], LocalText.Of(("en", "New information about the traveller"), ("ar", "معلومات جديدة عن المسافر"))),
        new("document-invalid", [Suspend, Revoke], LocalText.Of(("en", "The travel document is no longer valid"), ("ar", "وثيقة السفر لم تعد سارية"))),
        new("conditions-breached", [Suspend, Revoke], LocalText.Of(("en", "The conditions of the authorisation were breached"), ("ar", "مخالفة شروط التصريح"))),
        new("security-concern", [Suspend, Revoke], LocalText.Of(("en", "A security concern"), ("ar", "مخاوف أمنية"))),
        new("issue-resolved", [Reinstate], LocalText.Of(("en", "The issue was resolved"), ("ar", "تمت معالجة المسألة"))),
        new("suspension-ended", [Reinstate], LocalText.Of(("en", "The suspension period ended"), ("ar", "انتهت مدة الإيقاف"))),
    ];

    public bool Allows(string action) => Actions.Contains(action, StringComparer.Ordinal);
}

/// <summary>
/// ADR-063 (walkthrough item 13): one reason in the country's decision reason list. <paramref name="Outcome"/> is grant or
/// refuse. The label is what the traveller reads (through the hosting country); the hosting country sees only the code.
/// </summary>
public sealed record DecisionReason(string Code, string Outcome, LocalText Label)
{
    public const string Grant = "grant";
    public const string Refuse = "refuse";
    public const int MaxReasons = 50;

    /// <summary>ADR-092: the reason "Grant" opens with, and the one for a case approved although not everything passed.</summary>
    public const string CriteriaMet = "criteria-met";
    public const string OfficerReview = "officer-review";

    public static readonly IReadOnlyList<DecisionReason> Defaults =
    [
        new(CriteriaMet, Grant, LocalText.Of(("en", "All requirements are met"), ("ar", "استُوفيت جميع المتطلبات"))),
        new(OfficerReview, Grant, LocalText.Of(("en", "Approved after officer review"), ("ar", "تمت الموافقة بعد مراجعة الضابط"))),
        new("identity-not-established", Refuse, LocalText.Of(("en", "Your identity could not be confirmed"), ("ar", "تعذّر تأكيد هويتك"))),
        new("documents-insufficient", Refuse, LocalText.Of(("en", "Documents were missing or not sufficient"), ("ar", "المستندات ناقصة أو غير كافية"))),
        new("eligibility-not-met", Refuse, LocalText.Of(("en", "The eligibility requirements were not met"), ("ar", "لم تُستوفَ شروط الأهلية"))),
        new("previous-violation", Refuse, LocalText.Of(("en", "A previous breach of entry or stay conditions"), ("ar", "مخالفة سابقة لشروط الدخول أو الإقامة"))),
        new("entry-rules", Refuse, LocalText.Of(("en", "Refused under the destination's entry rules"), ("ar", "رُفض وفق قواعد الدخول في بلد الوجهة"))),
    ];

    public static IEnumerable<string> Validate(IReadOnlyList<DecisionReason>? reasons)
    {
        if (reasons is null || reasons.Count == 0)
        {
            yield break;
        }

        if (reasons.Count > MaxReasons)
        {
            yield return $"at most {MaxReasons} decision reasons";
        }

        if (reasons.Select(r => r.Code).Distinct(StringComparer.Ordinal).Count() != reasons.Count)
        {
            yield return "decision reason codes must be unique";
        }

        foreach (var outcome in new[] { Grant, Refuse })
        {
            if (!reasons.Any(r => r.Outcome == outcome))
            {
                yield return $"at least one decision reason for {outcome}";
            }
        }

        foreach (var reason in reasons)
        {
            if (string.IsNullOrWhiteSpace(reason.Code) || reason.Code.Length > 40 || !reason.Code.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'))
            {
                yield return $"decision reason '{reason.Code}': code is 1 to 40 lowercase letters, digits or '-'";
            }

            if (reason.Outcome is not (Grant or Refuse))
            {
                yield return $"decision reason '{reason.Code}': outcome is grant or refuse";
            }

            if (reason.Label is null || !reason.Label.TryGetValue("en", out var en) || string.IsNullOrWhiteSpace(en)
                || reason.Label.Count > 10 || reason.Label.Values.Any(v => v is null || v.Length > 200))
            {
                yield return $"decision reason '{reason.Code}': an English label and at most 10 languages of 200 characters";
            }
        }
    }
}

/// <summary>Evidence thresholds (ADR-039, in place of AMAN's ABIS thresholds): a reported check below them goes to an officer.</summary>
public sealed record EvidenceSettings(decimal? MinFaceMatchConfidence = null);

/// <summary>
/// ADR-049: how this country takes submissions. Whether it may be the primary (first approving) country for citizens
/// of countries that are not members. The payment mode and the exchange
/// rates for collecting other countries' fees were removed (Ahmad, 22 December 2026): each country collects its own fee.
/// ADR-051 decision 3: how many days after a refusal the country may be asked again in an amendment.
/// </summary>
/// <param name="AcceptPartiallyVerified">ADR-061 decision 6: take applications from travellers not yet confirmed in person by a member.</param>
/// <param name="TrustOtherConfirmations">ADR-061 decision 6: another member's in-person confirmation counts here (false: only this country's border).</param>
/// <param name="MinimumAge">ADR-063 (walkthrough item 15): the youngest age, in years, at which this country takes an application.</param>
/// <param name="MinimumPassportValidityMonths">ADR-063 (walkthrough item 15): months the passport must still be valid on the day of the application.</param>
/// <param name="ChipPassportRequired">ADR-063 (walkthrough item 8): only a passport whose chip VNTI verified is accepted; checked before payment.</param>
/// <param name="ClearanceWindowHours">ADR-063 (walkthrough item 14): how many hours before departure a traveller may ask for trip clearance.</param>
/// <param name="TravellerNoteFreeText">ADR-063 (walkthrough item 13): an officer may add free text to the note the traveller sees.</param>
/// <param name="ShowRefusalReason">ADR-089: the traveller reads the reason of a refusal; off: this country does not send it to the hosting country at all. The reason of an approval is never sent.</param>
/// <param name="SendRiskLevel">ADR-095: with this country's approval of its citizen, the other destinations get its risk level (the level only) and the officer's note to them.</param>
public sealed record ApplicationPreferences(
    bool AcceptNonMemberNationals = true,
    int ReapplyAfterDays = 0,
    bool AcceptPartiallyVerified = true,
    bool TrustOtherConfirmations = true,
    int MinimumAge = 18,
    int MinimumPassportValidityMonths = 6,
    bool ChipPassportRequired = false,
    int ClearanceWindowHours = ApplicationPreferences.DefaultClearanceWindowHours,
    bool TravellerNoteFreeText = true,
    IReadOnlyList<DocumentBlock>? WithheldDocuments = null,
    bool ShowRefusalReason = true,
    bool SendRiskLevel = true)
{
    /// <summary>Ahmad 23 December 2026: a trip is added at most 7 days before departure, unless the country sets another window.</summary>
    public const int DefaultClearanceWindowHours = 168;
}

/// <summary>
/// ADR-063 (walkthrough item 12): an exception to the default of sending a document a destination asks for: this
/// country, as the hosting country, does not send documents of <paramref name="DocumentType"/> to <paramref name="Destination"/>.
/// </summary>
public sealed record DocumentBlock(string Destination, string DocumentType)
{
    public const int MaxBlocks = 200;

    public string Encoded => $"{Destination.ToUpperInvariant()}:{DocumentType}";

    public static IEnumerable<string> Validate(IReadOnlyList<DocumentBlock>? blocks)
    {
        if (blocks is null)
        {
            yield break;
        }

        if (blocks.Count > MaxBlocks)
        {
            yield return $"at most {MaxBlocks} withheld document rules";
        }

        foreach (var b in blocks)
        {
            if (b.Destination is not { Length: 2 } || !b.Destination.All(char.IsAsciiLetter)
                || b.DocumentType is not { Length: > 0 and <= 40 } || !b.DocumentType.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'))
            {
                yield return $"withheld document rule '{b.Destination}:{b.DocumentType}': a two-letter country and a document type code";
            }
        }
    }
}

public sealed record CountrySettingsBody(BrandingSettings? Branding = null, CaseHandlingSettings? CaseHandling = null, EvidenceSettings? Evidence = null, ApplicationPreferences? Applications = null, Vnti.Core.Services.Assessments.RiskMatrixSettings? Risk = null, TripSettings? Trips = null)
{
    public static readonly CountrySettingsBody Defaults = new(new BrandingSettings(), new CaseHandlingSettings(), new EvidenceSettings(), new ApplicationPreferences(), Vnti.Core.Services.Assessments.RiskMatrixSettings.Empty, new TripSettings());
}

public sealed record CountrySettingsView(Guid Id, int VersionNumber, string Name, string? Description, SettingsStatus Status, CountrySettingsBody Body, string CreatedBy, DateTimeOffset CreatedAt, string? SubmittedBy, DateTimeOffset? SubmittedAt, string? ActivatedBy, DateTimeOffset? ActivatedAt);

public sealed record CountrySettingsInput(string Name, string? Description, CountrySettingsBody Body);

/// <summary>The settings version in force, as cached (ADR-043).</summary>
public sealed record ActiveCountrySettings(CountrySettingsBody Body, int Version);

/// <summary>
/// The active settings of this deployment, read by many requests: cached for a minute (ADR-043) and removed when a
/// version is activated, on every replica when Redis carries the backplane.
/// The load opens its own session: a background refresh may run after the request that started it has ended.
/// </summary>
public sealed class CountrySettingsCache(IFusionCache cache, ISessionFactory store)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    private readonly FusionCacheEntryOptions Options = CacheKeys.Reference(Lifetime, cache);

    public ValueTask<ActiveCountrySettings> GetAsync(CancellationToken cancellationToken) =>
        cache.GetOrSetAsync<ActiveCountrySettings>(CacheKeys.ActiveCountrySettings, (_, ct) => LoadAsync(ct), Options, cancellationToken);

    private async Task<ActiveCountrySettings> LoadAsync(CancellationToken cancellationToken)
    {
        using var session = store.OpenStatelessSession();
        var active = await session.Query<CountrySettingsVersion>().Where(v => v.Status == SettingsStatus.Active).SingleOrDefaultAsync(cancellationToken);
        return new ActiveCountrySettings(
            active is null ? CountrySettingsBody.Defaults : SvcCountrySettings.WithDefaults(SvcCountrySettings.Parse(active.BodyJson)),
            active?.VersionNumber ?? 0);
    }

    public ValueTask InvalidateAsync(CancellationToken cancellationToken = default) => cache.RemoveAsync(CacheKeys.ActiveCountrySettings, token: cancellationToken);
}

/// <summary>
/// Versioned portal settings of this deployment (ADR-039, after AMAN's system preferences): drafts change, one
/// administrator submits and a second activates (dual control, FR-AUD-010), exactly one version is active and the
/// previous one becomes inactive. Secrets never live here; programme and retention stay in deployment configuration.
/// </summary>
public sealed partial class SvcCountrySettings(UnitOfWork unitOfWork, SvcAudit audit, CountrySettingsCache cache, TimeProvider timeProvider, string? countryCode)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public const int MaxLogoLength = 200_000;

    public static readonly IReadOnlyList<string> Backdrops = ["aurora", "globe", "plain"];

    public async Task<IReadOnlyList<CountrySettingsView>> ListAsync(CancellationToken cancellationToken) =>
        (await unitOfWork.Session.Query<CountrySettingsVersion>().OrderByDescending(v => v.VersionNumber).ToListAsync(cancellationToken)).Select(ToView).ToList();

    public async Task<CountrySettingsView> GetAsync(Guid id, CancellationToken cancellationToken) => ToView(await FindAsync(id, cancellationToken));

    /// <summary>The settings in force, with defaults for anything never set.</summary>
    public async Task<(CountrySettingsBody Body, int Version)> ActiveAsync(CancellationToken cancellationToken)
    {
        var settings = await cache.GetAsync(cancellationToken);
        return (settings.Body, settings.Version);
    }

    public async Task<CountrySettingsView> CreateDraftAsync(CountrySettingsInput input, string actor, CancellationToken cancellationToken)
    {
        var body = Check(input);
        var session = unitOfWork.Session;
        if (await session.Query<CountrySettingsVersion>().AnyAsync(v => v.Status == SettingsStatus.Draft, cancellationToken))
        {
            throw ServiceProblemException.Conflict("draft-exists", "a draft already exists; edit or submit it");
        }

        var next = (await session.Query<CountrySettingsVersion>().Select(v => (int?)v.VersionNumber).MaxAsync(cancellationToken) ?? 0) + 1;
        var version = CountrySettingsVersion.Create(Guid.CreateVersion7(), next, input.Name.Trim(), input.Description?.Trim(), JsonSerializer.Serialize(body, Json), actor, timeProvider.GetUtcNow());
        await session.SaveAsync(version, cancellationToken);
        await AuditAsync(actor, "settings.draft-created", version, null, cancellationToken);
        return ToView(version);
    }

    public async Task<CountrySettingsView> UpdateDraftAsync(Guid id, CountrySettingsInput input, string actor, CancellationToken cancellationToken)
    {
        var body = Check(input);
        var version = await FindAsync(id, cancellationToken);
        if (version.Status != SettingsStatus.Draft)
        {
            throw ServiceProblemException.Conflict("not-draft", "only a draft changes; duplicate this version to change it");
        }

        version.Name = input.Name.Trim();
        version.Description = input.Description?.Trim();
        version.BodyJson = JsonSerializer.Serialize(body, Json);
        await AuditAsync(actor, "settings.draft-updated", version, null, cancellationToken);
        return ToView(version);
    }

    public async Task<CountrySettingsView> SubmitAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var version = await FindAsync(id, cancellationToken);
        if (version.Status != SettingsStatus.Draft)
        {
            throw ServiceProblemException.Conflict("not-draft", "only a draft is submitted");
        }

        version.Status = SettingsStatus.AwaitingActivation;
        version.SubmittedBy = actor;
        version.SubmittedAt = timeProvider.GetUtcNow();
        await AuditAsync(actor, "settings.submitted", version, null, cancellationToken);
        return ToView(version);
    }

    public async Task<CountrySettingsView> ReturnAsync(Guid id, string reason, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
        {
            throw ServiceProblemException.Invalid("reason", "record why, at most 500 characters");
        }

        var version = await FindAsync(id, cancellationToken);
        if (version.Status != SettingsStatus.AwaitingActivation)
        {
            throw ServiceProblemException.Conflict("not-submitted", "only a submitted version is returned");
        }

        version.Status = SettingsStatus.Draft;
        version.SubmittedBy = null;
        version.SubmittedAt = null;
        await AuditAsync(actor, "settings.returned", version, reason, cancellationToken);
        return ToView(version);
    }

    /// <summary>Second half of dual control: a different administrator activates; the previous active version becomes inactive.</summary>
    public async Task<CountrySettingsView> ActivateAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var version = await FindAsync(id, cancellationToken);
        if (version.Status != SettingsStatus.AwaitingActivation)
        {
            throw ServiceProblemException.Conflict("not-submitted", "submit the version first");
        }

        if (version.SubmittedBy == actor)
        {
            await AuditAsync(actor, "settings.activated", version, "activator submitted it", cancellationToken, AuditOutcomes.Denied);
            throw ServiceProblemException.Forbidden("dual-control", "a second administrator must activate the settings");
        }

        foreach (var active in await session.Query<CountrySettingsVersion>().Where(v => v.Status == SettingsStatus.Active).ToListAsync(cancellationToken))
        {
            active.Status = SettingsStatus.Inactive;
        }

        // The partial unique index allows one active row: write the old one first.
        await session.FlushAsync(cancellationToken);
        version.Status = SettingsStatus.Active;
        version.ActivatedBy = actor;
        version.ActivatedAt = timeProvider.GetUtcNow();
        await AuditAsync(actor, "settings.activated", version, $"submitted by {version.SubmittedBy}", cancellationToken);
        unitOfWork.AfterCommit(cache.InvalidateAsync);
        return ToView(version);
    }

    /// <summary>A new draft with the content of an existing version (AMAN's duplicate action).</summary>
    public async Task<CountrySettingsView> DuplicateAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var source = await FindAsync(id, cancellationToken);
        return await CreateDraftAsync(new CountrySettingsInput($"{source.Name} (copy)", source.Description, Parse(source.BodyJson)), actor, cancellationToken);
    }

    public static CountrySettingsBody WithDefaults(CountrySettingsBody body) => new(
        body.Branding ?? new BrandingSettings(),
        WithReasons(body.CaseHandling ?? new CaseHandlingSettings()),
        body.Evidence ?? new EvidenceSettings(),
        body.Applications ?? new ApplicationPreferences(),
        body.Risk ?? Vnti.Core.Services.Assessments.RiskMatrixSettings.Empty,
        body.Trips ?? new TripSettings());

    // ADR-063: the reason list in force is always written out, so an editor starts from it.
    private static CaseHandlingSettings WithReasons(CaseHandlingSettings handling) => handling with
    {
        DecisionReasons = handling.Reasons,
        LegalBases = handling.LegalBasisList,
        StatusReasons = handling.StatusReasonList,
        ClaimIdleMinutes = handling.ClaimReleaseMinutes,
        ClaimIdleHours = null,
        AfterApproval = handling.AfterApprovalRules,
    };

    public static CountrySettingsBody Parse(string json) => JsonSerializer.Deserialize<CountrySettingsBody>(json, Json) ?? CountrySettingsBody.Defaults;

    /// <summary>Problems with a body; thrown as one invalid-input problem.</summary>
    public static IReadOnlyList<string> Problems(CountrySettingsBody body)
    {
        var problems = new List<string>();
        var b = body.Branding ?? new BrandingSettings();
        foreach (var (name, value, max) in new[] { ("title", b.Title, 60), ("titleAr", b.TitleAr, 60), ("slogan", b.Slogan, 140), ("sloganAr", b.SloganAr, 140) })
        {
            if (value is { } v && v.Length > max)
            {
                problems.Add($"{name} is at most {max} characters");
            }
        }

        foreach (var (name, value) in new[] { ("primary", b.Primary), ("accent", b.Accent), ("sidebar", b.Sidebar) })
        {
            if (!string.IsNullOrEmpty(value) && !Colour().IsMatch(value))
            {
                problems.Add($"{name} must be a colour like #1f4e8c");
            }
        }

        if (b.LoginBackdrop is { } backdrop && !Backdrops.Contains(backdrop))
        {
            problems.Add($"loginBackdrop is one of {string.Join(", ", Backdrops)}");
        }

        if (b.Logo is { } logo && (logo.Length > MaxLogoLength || !Logo().IsMatch(logo)))
        {
            problems.Add("logo must be a PNG, WebP or SVG data URL of at most 150 KB");
        }

        var c = body.CaseHandling ?? new CaseHandlingSettings();
        if (c.DefaultDueHours is < 1 or > 8760 || c.RfiDefaultDays is < 1 or > 30)
        {
            problems.Add("default due hours 1 to 8760, information request 1 to 30 days");
        }

        problems.AddRange(DecisionReason.Validate(c.DecisionReasons));
        problems.AddRange(CodedLabel.Validate("legal bases", c.LegalBases));
        problems.AddRange(CodedLabel.Validate("status reasons", c.StatusReasons?.Select(r => new CodedLabel(r.Code, r.Label))));
        if (c.StatusReasons?.Any(r => r.Actions is not { Count: > 0 } || r.Actions.Any(a => a is not (StatusReason.Suspend or StatusReason.Revoke or StatusReason.Reinstate))) == true)
        {
            problems.Add("each status reason applies to suspend, revoke and/or reinstate");
        }

        if (!string.IsNullOrWhiteSpace(c.TimeZone) && Vnti.Core.Services.Movement.SourceTimeZones.Find(c.TimeZone) is null)
        {
            problems.Add($"time zone '{c.TimeZone}' is not a known IANA zone");
        }

        if (c.ClaimReleaseMinutes is not 0 and (< 5 or > 43_200) || c.RequestResponseDays is < 1 or > 90)
        {
            problems.Add("claim release 5 to 43200 minutes (0: never), request response target 1 to 90 days");
        }

        problems.AddRange(c.AfterApprovalRules.Problems());
        problems.AddRange((body.Trips ?? new TripSettings()).Problems());

        if (c.ScreeningWorkflow is { Length: > 60 })
        {
            problems.Add("screening workflow code is at most 60 characters");
        }
        problems.AddRange(DocumentBlock.Validate(body.Applications?.WithheldDocuments));

        if (body.Evidence?.MinFaceMatchConfidence is < 0 or > 1)
        {
            problems.Add("minimum face match confidence is between 0 and 1");
        }

        var a = body.Applications ?? new ApplicationPreferences();
        if (a.ReapplyAfterDays is < 0 or > 3650)
        {
            problems.Add("waiting period after a refusal is 0 to 3650 days");
        }

        if (a.MinimumAge is < 0 or > 30)
        {
            problems.Add("minimum age is 0 to 30 years");
        }

        if (a.MinimumPassportValidityMonths is < 0 or > 24)
        {
            problems.Add("minimum passport validity is 0 to 24 months");
        }

        if (a.ClearanceWindowHours is < 1 or > 168)
        {
            problems.Add("trip clearance window is 1 to 168 hours");
        }

        problems.AddRange(Vnti.Core.Services.Assessments.RiskEvaluator.Validate(body.Risk));
        return problems;
    }

    private static CountrySettingsBody Check(CountrySettingsInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 80 || input.Description is { Length: > 500 })
        {
            throw ServiceProblemException.Invalid("name", "name of 1 to 80 characters, description at most 500");
        }

        var body = WithDefaults(input.Body ?? CountrySettingsBody.Defaults);
        if (Problems(body) is { Count: > 0 } problems)
        {
            throw ServiceProblemException.Invalid("settings", string.Join("; ", problems));
        }

        return body;
    }

    private async Task<CountrySettingsVersion> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await unitOfWork.Session.GetAsync<CountrySettingsVersion>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("settings version");

    private Task AuditAsync(string actor, string action, CountrySettingsVersion version, string? reason, CancellationToken cancellationToken, string outcome = AuditOutcomes.Succeeded) =>
        audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, action, outcome, countryCode, TargetType: nameof(CountrySettingsVersion), TargetId: $"v{version.VersionNumber}", Reason: reason), cancellationToken);

    private static CountrySettingsView ToView(CountrySettingsVersion v) =>
        new(v.Id, v.VersionNumber, v.Name, v.Description, v.Status, WithDefaults(Parse(v.BodyJson)), v.CreatedBy, v.CreatedAt, v.SubmittedBy, v.SubmittedAt, v.ActivatedBy, v.ActivatedAt);

    [GeneratedRegex("^#[0-9a-fA-F]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex Colour();

    [GeneratedRegex("^data:image/(png|webp|svg\\+xml);base64,[A-Za-z0-9+/=]+$", RegexOptions.CultureInvariant)]
    private static partial Regex Logo();
}

/// <summary>OP item 1: reads a From/To range in this country's local days, from its settings' time zone; a bad range is refused (400).</summary>
public sealed class CountryDays(CountrySettingsCache settings, TimeProvider timeProvider)
{
    public async Task<Vnti.Core.Services.Common.DateRange?> ParseAsync(string? from, string? to, CancellationToken cancellationToken)
    {
        var handling = (await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new CaseHandlingSettings();
        return Vnti.Core.Services.Common.DateRange.Parse(from, to, handling.Zone, timeProvider.GetUtcNow());
    }
}
