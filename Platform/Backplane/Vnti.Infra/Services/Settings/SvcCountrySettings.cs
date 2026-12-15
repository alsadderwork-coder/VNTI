using System.Text.Json;
using System.Text.RegularExpressions;
using NHibernate.Linq;
using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Settings;
using Vnti.Core.Services;
using Vnti.Infra.Audit;
using Vnti.Infra.Persistence;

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
    string? Logo = null);

/// <summary>
/// Defaults for officer work that a country may tune without a release: the review due time when a human task sets
/// none, and the reply time of an information request when the officer gives none.
/// </summary>
public sealed record CaseHandlingSettings(int? DefaultDueHours = null, int RfiDefaultDays = 14);

/// <summary>Evidence thresholds (ADR-039, in place of AMAN's ABIS thresholds): a reported check below them goes to an officer.</summary>
public sealed record EvidenceSettings(decimal? MinFaceMatchConfidence = null);

public sealed record CountrySettingsBody(BrandingSettings? Branding = null, CaseHandlingSettings? CaseHandling = null, EvidenceSettings? Evidence = null)
{
    public static readonly CountrySettingsBody Defaults = new(new BrandingSettings(), new CaseHandlingSettings(), new EvidenceSettings());
}

public sealed record CountrySettingsView(Guid Id, int VersionNumber, string Name, string? Description, SettingsStatus Status, CountrySettingsBody Body, string CreatedBy, DateTimeOffset CreatedAt, string? SubmittedBy, DateTimeOffset? SubmittedAt, string? ActivatedBy, DateTimeOffset? ActivatedAt);

public sealed record CountrySettingsInput(string Name, string? Description, CountrySettingsBody Body);

/// <summary>The active settings of this deployment, read by many requests: kept for a minute and dropped on activation.</summary>
public sealed class CountrySettingsCache
{
    private readonly Lock gate = new();
    private (CountrySettingsBody Body, int Version, DateTimeOffset LoadedAt)? current;

    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    public bool TryGet(DateTimeOffset now, out CountrySettingsBody body, out int version)
    {
        lock (gate)
        {
            if (current is { } c && now - c.LoadedAt < Lifetime)
            {
                (body, version) = (c.Body, c.Version);
                return true;
            }
        }

        (body, version) = (CountrySettingsBody.Defaults, 0);
        return false;
    }

    public void Set(CountrySettingsBody body, int version, DateTimeOffset now)
    {
        lock (gate)
        {
            current = (body, version, now);
        }
    }

    public void Invalidate()
    {
        lock (gate)
        {
            current = null;
        }
    }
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
        var now = timeProvider.GetUtcNow();
        if (cache.TryGet(now, out var cached, out var cachedVersion))
        {
            return (cached, cachedVersion);
        }

        var active = await unitOfWork.Session.Query<CountrySettingsVersion>().Where(v => v.Status == SettingsStatus.Active).SingleOrDefaultAsync(cancellationToken);
        var body = active is null ? CountrySettingsBody.Defaults : WithDefaults(Parse(active.BodyJson));
        cache.Set(body, active?.VersionNumber ?? 0, now);
        return (body, active?.VersionNumber ?? 0);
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
        cache.Invalidate();
        return ToView(version);
    }

    /// <summary>A new draft with the content of an existing version (AMAN's duplicate action).</summary>
    public async Task<CountrySettingsView> DuplicateAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var source = await FindAsync(id, cancellationToken);
        return await CreateDraftAsync(new CountrySettingsInput($"{source.Name} (copy)", source.Description, Parse(source.BodyJson)), actor, cancellationToken);
    }

    public static CountrySettingsBody WithDefaults(CountrySettingsBody body) => new(body.Branding ?? new BrandingSettings(), body.CaseHandling ?? new CaseHandlingSettings(), body.Evidence ?? new EvidenceSettings());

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

        if (body.Evidence?.MinFaceMatchConfidence is < 0 or > 1)
        {
            problems.Add("minimum face match confidence is between 0 and 1");
        }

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
