using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Workflow;

public sealed record CountryLookupSummary(string Code, LocalText Name, int Items, int ActiveItems, IReadOnlyList<string> UsedBy, string UpdatedBy, DateTimeOffset UpdatedAt);

public sealed record CountryLookupItemView(Guid Id, string Code, LocalText Label, int SortIndex, DateTimeOffset ActiveFrom, DateTimeOffset? ActiveTo, bool Active, string UpdatedBy, DateTimeOffset UpdatedAt);

public sealed record CountryLookupView(string Code, LocalText Name, IReadOnlyList<CountryLookupItemView> Items, IReadOnlyList<string> UsedBy, string CreatedBy, DateTimeOffset CreatedAt, string UpdatedBy, DateTimeOffset UpdatedAt);

public sealed record CountryLookupInput(string? Code, LocalText? Name);

/// <param name="SortIndex">Null puts the item after the lookup's current last one.</param>
/// <param name="ActiveFrom">Null means now.</param>
/// <param name="ActiveTo">Exclusive; null means open-ended.</param>
public sealed record CountryLookupItemInput(string? Code, LocalText? Label, int? SortIndex = null, DateTimeOffset? ActiveFrom = null, DateTimeOffset? ActiveTo = null);

public sealed record LookupPackageItem(string Code, LocalText Label, int SortIndex, DateTimeOffset ActiveFrom, DateTimeOffset? ActiveTo);

public sealed record LookupPackageEntry(string Code, LocalText Name, IReadOnlyList<LookupPackageItem> Items);

/// <summary>ADR-072: the export file of the lookup library (as AMAN's lookup package).</summary>
public sealed record LookupPackage(int Format, string Country, DateTimeOffset ExportedAt, IReadOnlyList<LookupPackageEntry> Lookups)
{
    public const int CurrentFormat = 1;
}

public sealed record LookupImportInput(LookupPackage? Package, bool Overwrite);

public sealed record LookupImportResult(IReadOnlyList<string> Created, IReadOnlyList<string> Merged, IReadOnlyList<string> Skipped);

/// <summary>
/// ADR-072 (after AMAN's System &gt; Lookups): this country's lookup library. A form's list control and a service's
/// choice question name a lookup by code; submitting a service version copies the active items in (as forms are
/// copied in, ADR-059), so the library changes freely and never changes a submitted or published version. Items are
/// never deleted: an end date retires one.
/// </summary>
public sealed class SvcCountryLookups(UnitOfWork unitOfWork, SvcAudit audit, NodeSettings node, SvcCountryProfile profile, TimeProvider timeProvider)
{
    public const int MaxLookups = 200;

    /// <summary>ADR-098: the lookup the travellers' address form offers for this country; a change of it is published to every home service.</summary>
    public const string Cities = "cities";

    /// <summary>Labels and names need text in this language; the others are optional.</summary>
    public const string DefaultLanguage = ContentLanguages.Default;

    public async Task<IReadOnlyList<CountryLookupSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var lookups = await session.Query<CountryLookup>().OrderBy(l => l.Code).ToListAsync(cancellationToken);
        var items = (await session.Query<CountryLookupItem>().ToListAsync(cancellationToken)).ToLookup(i => i.LookupId);
        var usage = await UsageAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        return lookups.Select(l => new CountryLookupSummary(l.Code, Name(l), items[l.Id].Count(), items[l.Id].Count(i => IsActive(i, now)),
            usage.GetValueOrDefault(l.Code) ?? [], l.UpdatedBy, l.UpdatedAt)).ToList();
    }

    public async Task<CountryLookupView> GetAsync(string code, CancellationToken cancellationToken)
    {
        var lookup = await FindAsync(code, cancellationToken) ?? throw ServiceProblemException.NotFound("lookup");
        return await ToViewAsync(lookup, cancellationToken);
    }

    /// <summary>Every lookup with its active items in order: what a form preview offers and what a submission copies in.</summary>
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<LookupOption>>> ActiveAsync(CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var lookups = await session.Query<CountryLookup>().ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var items = (await session.Query<CountryLookupItem>().ToListAsync(cancellationToken)).Where(i => IsActive(i, now)).ToLookup(i => i.LookupId);
        return lookups.ToDictionary(l => l.Code, l => (IReadOnlyList<LookupOption>)Ordered(items[l.Id]).Select(i => new LookupOption(i.Code, Label(i))).ToList(), StringComparer.Ordinal);
    }

    public async Task<CountryLookupView> CreateAsync(CountryLookupInput input, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var code = Normalise(input.Code);
        Require(Lookup.NameProblems(code, input.Name, DefaultLanguage));
        var session = unitOfWork.Session;
        if (await FindAsync(code, cancellationToken) is not null)
        {
            throw ServiceProblemException.Conflict("lookup-exists", $"lookup '{code}' exists already");
        }

        if (await session.Query<CountryLookup>().CountAsync(cancellationToken) >= MaxLookups)
        {
            throw ServiceProblemException.Conflict("too-many-lookups", $"a country keeps at most {MaxLookups} lookups");
        }

        var lookup = CountryLookup.Create(Guid.CreateVersion7(), node.CountryValue, code, Json(input.Name!), actor, timeProvider.GetUtcNow());
        await session.SaveAsync(lookup, cancellationToken);
        await AuditAsync(actor, "lookup.created", code, null, cancellationToken);
        await session.FlushAsync(cancellationToken);
        return await ToViewAsync(lookup, cancellationToken);
    }

    /// <summary>Renames the lookup. The code does not change: forms and services name it.</summary>
    public async Task<CountryLookupView> UpdateAsync(string code, CountryLookupInput input, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var lookup = await FindAsync(code, cancellationToken) ?? throw ServiceProblemException.NotFound("lookup");
        if (input.Code is { Length: > 0 } other && Normalise(other) != lookup.Code)
        {
            throw ServiceProblemException.Invalid("code", "a lookup keeps its code: forms and services name it");
        }

        Require(Lookup.NameProblems(lookup.Code, input.Name, DefaultLanguage));
        lookup.NameJson = Json(input.Name!);
        Touch(lookup, actor);
        await AuditAsync(actor, "lookup.updated", lookup.Code, null, cancellationToken);
        await unitOfWork.Session.FlushAsync(cancellationToken);
        return await ToViewAsync(lookup, cancellationToken);
    }

    public async Task<CountryLookupView> AddItemAsync(string code, CountryLookupItemInput input, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var lookup = await FindAsync(code, cancellationToken) ?? throw ServiceProblemException.NotFound("lookup");
        var items = await ItemsAsync(lookup.Id, cancellationToken);
        var itemCode = (input.Code ?? string.Empty).Trim();
        CheckItem(lookup, itemCode, input);
        if (items.Any(i => i.Code == itemCode))
        {
            throw ServiceProblemException.Conflict("item-exists", $"lookup '{lookup.Code}' has the code '{itemCode}' already; retire or edit it");
        }

        if (items.Count >= Lookup.MaxOptions)
        {
            throw ServiceProblemException.Conflict("too-many-items", $"a lookup keeps at most {Lookup.MaxOptions} items");
        }

        var now = timeProvider.GetUtcNow();
        var sort = input.SortIndex ?? (items.Count == 0 ? 0 : items.Max(i => i.SortIndex) + 1);
        await unitOfWork.Session.SaveAsync(CountryLookupItem.Create(Guid.CreateVersion7(), lookup.Id, itemCode, Json(input.Label!), sort, input.ActiveFrom ?? now, input.ActiveTo, actor, now), cancellationToken);
        Touch(lookup, actor);
        await AuditAsync(actor, "lookup.item-added", lookup.Code, itemCode, cancellationToken);
        await unitOfWork.Session.FlushAsync(cancellationToken);
        await PublishAsync(lookup.Code, cancellationToken);
        return await ToViewAsync(lookup, cancellationToken);
    }

    /// <summary>Changes an item; clearing its end date brings a retired item back.</summary>
    public async Task<CountryLookupView> UpdateItemAsync(string code, Guid id, CountryLookupItemInput input, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var (lookup, item) = await FindItemAsync(code, id, cancellationToken);
        var itemCode = (input.Code ?? item.Code).Trim();
        CheckItem(lookup, itemCode, input with { ActiveFrom = input.ActiveFrom ?? item.ActiveFrom });
        if (itemCode != item.Code)
        {
            // An answer stores the code, so a code once offered keeps its meaning: retire the item and add a new one instead.
            throw ServiceProblemException.Invalid("code", "an item keeps its code: answers store it. Retire the item and add a new one");
        }

        item.LabelJson = Json(input.Label!);
        item.SortIndex = input.SortIndex ?? item.SortIndex;
        item.ActiveFrom = input.ActiveFrom ?? item.ActiveFrom;
        item.ActiveTo = input.ActiveTo;
        item.UpdatedBy = actor;
        item.UpdatedAt = timeProvider.GetUtcNow();
        Touch(lookup, actor);
        await AuditAsync(actor, "lookup.item-updated", lookup.Code, item.Code, cancellationToken);
        await unitOfWork.Session.FlushAsync(cancellationToken);
        await PublishAsync(lookup.Code, cancellationToken);
        return await ToViewAsync(lookup, cancellationToken);
    }

    /// <summary>Retires the item now (as AMAN's deactivate). It is not deleted: versions that copied it keep it.</summary>
    public async Task<CountryLookupView> RetireItemAsync(string code, Guid id, string actor, CancellationToken cancellationToken)
    {
        var (lookup, item) = await FindItemAsync(code, id, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (IsActive(item, now) || item.ActiveFrom > now)
        {
            // A future item collapses to an empty window, never an end before its start.
            item.ActiveTo = item.ActiveFrom > now ? item.ActiveFrom : now;
            item.UpdatedBy = actor;
            item.UpdatedAt = now;
            Touch(lookup, actor);
            await AuditAsync(actor, "lookup.item-retired", lookup.Code, item.Code, cancellationToken);
            await unitOfWork.Session.FlushAsync(cancellationToken);
            await PublishAsync(lookup.Code, cancellationToken);
        }

        return await ToViewAsync(lookup, cancellationToken);
    }

    /// <summary>The named lookups with every item (retired ones too), or the whole library when none are named.</summary>
    public async Task<LookupPackage> ExportAsync(IReadOnlyList<string>? codes, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var wanted = (codes ?? []).Select(Normalise).Where(c => c.Length > 0).ToHashSet(StringComparer.Ordinal);
        var lookups = (await session.Query<CountryLookup>().OrderBy(l => l.Code).ToListAsync(cancellationToken)).Where(l => wanted.Count == 0 || wanted.Contains(l.Code)).ToList();
        var missing = wanted.Except(lookups.Select(l => l.Code)).ToList();
        if (missing.Count > 0)
        {
            throw ServiceProblemException.NotFound($"lookup {string.Join(", ", missing)}");
        }

        var items = (await session.Query<CountryLookupItem>().ToListAsync(cancellationToken)).ToLookup(i => i.LookupId);
        return new LookupPackage(LookupPackage.CurrentFormat, node.CountryValue, timeProvider.GetUtcNow(),
            lookups.Select(l => new LookupPackageEntry(l.Code, Name(l), Ordered(items[l.Id]).Select(i => new LookupPackageItem(i.Code, Label(i), i.SortIndex, i.ActiveFrom, i.ActiveTo)).ToList())).ToList());
    }

    /// <summary>
    /// Adds the package's lookups. A lookup whose code exists is skipped unless <paramref name="input"/> asks to
    /// overwrite: then its name is replaced, its items are added or changed by code, and items the package does not
    /// carry are left as they are (never deleted). The whole package is checked before anything is written.
    /// </summary>
    public async Task<LookupImportResult> ImportAsync(LookupImportInput input, string actor, CancellationToken cancellationToken)
    {
        var package = input?.Package ?? throw ServiceProblemException.Invalid("package", "a lookup package is required");
        if (package.Format != LookupPackage.CurrentFormat || package.Lookups is null)
        {
            throw ServiceProblemException.Invalid("package", $"this is not a lookup package of format {LookupPackage.CurrentFormat}");
        }

        var problems = new List<string>();
        foreach (var entry in package.Lookups)
        {
            problems.AddRange(Lookup.NameProblems(entry.Code ?? string.Empty, entry.Name, DefaultLanguage));
            var entryItems = entry.Items ?? [];
            if (entryItems.Count > Lookup.MaxOptions || entryItems.Select(i => i.Code).Distinct(StringComparer.Ordinal).Count() != entryItems.Count)
            {
                problems.Add($"lookup '{entry.Code}': at most {Lookup.MaxOptions} items with unique codes");
            }

            foreach (var item in entryItems)
            {
                problems.AddRange(Lookup.ItemProblems(entry.Code ?? string.Empty, item.Code ?? string.Empty, item.Label, DefaultLanguage));
                if (item.ActiveTo is { } end && end < item.ActiveFrom)
                {
                    problems.Add($"lookup '{entry.Code}' item '{item.Code}': ends before it starts");
                }
            }
        }

        if (package.Lookups.Select(l => l.Code).Distinct(StringComparer.Ordinal).Count() != package.Lookups.Count)
        {
            problems.Add("each lookup appears once in a package");
        }

        Require(problems);
        var session = unitOfWork.Session;
        var existing = (await session.Query<CountryLookup>().ToListAsync(cancellationToken)).ToDictionary(l => l.Code, StringComparer.Ordinal);
        if (existing.Count + package.Lookups.Count(l => !existing.ContainsKey(l.Code)) > MaxLookups)
        {
            throw ServiceProblemException.Conflict("too-many-lookups", $"a country keeps at most {MaxLookups} lookups");
        }

        var now = timeProvider.GetUtcNow();
        List<string> created = [], merged = [], skipped = [];
        foreach (var entry in package.Lookups)
        {
            if (existing.TryGetValue(entry.Code, out var lookup))
            {
                if (!input.Overwrite)
                {
                    skipped.Add(entry.Code);
                    continue;
                }

                lookup.NameJson = Json(entry.Name);
                Touch(lookup, actor);
                var items = (await ItemsAsync(lookup.Id, cancellationToken)).ToDictionary(i => i.Code, StringComparer.Ordinal);
                if (items.Count + entry.Items.Count(i => !items.ContainsKey(i.Code)) > Lookup.MaxOptions)
                {
                    throw ServiceProblemException.Conflict("too-many-items", $"lookup '{entry.Code}' would have more than {Lookup.MaxOptions} items");
                }

                foreach (var item in entry.Items)
                {
                    if (items.TryGetValue(item.Code, out var current))
                    {
                        current.LabelJson = Json(item.Label);
                        current.SortIndex = item.SortIndex;
                        current.ActiveFrom = item.ActiveFrom;
                        current.ActiveTo = item.ActiveTo;
                        current.UpdatedBy = actor;
                        current.UpdatedAt = now;
                    }
                    else
                    {
                        await session.SaveAsync(CountryLookupItem.Create(Guid.CreateVersion7(), lookup.Id, item.Code, Json(item.Label), item.SortIndex, item.ActiveFrom, item.ActiveTo, actor, now), cancellationToken);
                    }
                }

                merged.Add(entry.Code);
                await AuditAsync(actor, "lookup.imported", entry.Code, "merged", cancellationToken);
                continue;
            }

            lookup = CountryLookup.Create(Guid.CreateVersion7(), node.CountryValue, entry.Code, Json(entry.Name), actor, now);
            await session.SaveAsync(lookup, cancellationToken);
            foreach (var item in entry.Items)
            {
                await session.SaveAsync(CountryLookupItem.Create(Guid.CreateVersion7(), lookup.Id, item.Code, Json(item.Label), item.SortIndex, item.ActiveFrom, item.ActiveTo, actor, now), cancellationToken);
            }

            created.Add(entry.Code);
            await AuditAsync(actor, "lookup.imported", entry.Code, "created", cancellationToken);
        }

        await session.FlushAsync(cancellationToken);
        if (created.Concat(merged).Contains(Cities, StringComparer.Ordinal))
        {
            await PublishAsync(Cities, cancellationToken);
        }

        return new LookupImportResult(created, merged, skipped);
    }

    private async Task PublishAsync(string code, CancellationToken cancellationToken)
    {
        if (code == Cities)
        {
            await profile.PublishAsync(cancellationToken);
        }
    }

    internal static bool IsActive(CountryLookupItem item, DateTimeOffset now) => item.ActiveFrom <= now && (item.ActiveTo is null || item.ActiveTo > now);

    private static IEnumerable<CountryLookupItem> Ordered(IEnumerable<CountryLookupItem> items) => items.OrderBy(i => i.SortIndex).ThenBy(i => i.Code, StringComparer.Ordinal);

    private static void CheckItem(CountryLookup lookup, string code, CountryLookupItemInput input)
    {
        var problems = Lookup.ItemProblems(lookup.Code, code, input.Label, DefaultLanguage).ToList();
        if (input.ActiveTo is { } end && input.ActiveFrom is { } start && end < start)
        {
            problems.Add("the end date is before the start date");
        }

        if (input.SortIndex is < 0 or > 10_000)
        {
            problems.Add("the sort order is 0 to 10000");
        }

        Require(problems);
    }

    private static void Require(IEnumerable<string> problems)
    {
        var list = problems.ToList();
        if (list.Count > 0)
        {
            throw ServiceProblemException.Invalid("lookup-invalid", string.Join("; ", list));
        }
    }

    private void Touch(CountryLookup lookup, string actor)
    {
        lookup.UpdatedBy = actor;
        lookup.UpdatedAt = timeProvider.GetUtcNow();
    }

    private async Task<CountryLookupView> ToViewAsync(CountryLookup lookup, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var items = Ordered(await ItemsAsync(lookup.Id, cancellationToken))
            .Select(i => new CountryLookupItemView(i.Id, i.Code, Label(i), i.SortIndex, i.ActiveFrom, i.ActiveTo, IsActive(i, now), i.UpdatedBy, i.UpdatedAt)).ToList();
        return new CountryLookupView(lookup.Code, Name(lookup), items, (await UsageAsync(cancellationToken)).GetValueOrDefault(lookup.Code) ?? [], lookup.CreatedBy, lookup.CreatedAt, lookup.UpdatedBy, lookup.UpdatedAt);
    }

    private async Task<List<CountryLookupItem>> ItemsAsync(Guid lookupId, CancellationToken cancellationToken) =>
        await unitOfWork.Session.Query<CountryLookupItem>().Where(i => i.LookupId == lookupId).ToListAsync(cancellationToken);

    private async Task<(CountryLookup Lookup, CountryLookupItem Item)> FindItemAsync(string code, Guid id, CancellationToken cancellationToken)
    {
        var lookup = await FindAsync(code, cancellationToken) ?? throw ServiceProblemException.NotFound("lookup");
        var item = await unitOfWork.Session.GetAsync<CountryLookupItem>(id, cancellationToken);
        return item is null || item.LookupId != lookup.Id ? throw ServiceProblemException.NotFound("lookup item") : (lookup, item);
    }

    private async Task<CountryLookup?> FindAsync(string? code, CancellationToken cancellationToken)
    {
        var key = Normalise(code);
        return await unitOfWork.Session.Query<CountryLookup>().Where(l => l.Code == key).SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Which forms and services name each lookup (services: product code and version, retired ones left out).</summary>
    private async Task<Dictionary<string, List<string>>> UsageAsync(CancellationToken cancellationToken)
    {
        var usage = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Add(string? lookup, string user)
        {
            if (string.IsNullOrWhiteSpace(lookup))
            {
                return;
            }

            if (!usage.TryGetValue(lookup, out var list))
            {
                usage[lookup] = list = [];
            }

            if (!list.Contains(user))
            {
                list.Add(user);
            }
        }

        foreach (var form in await unitOfWork.Session.Query<CountryForm>().ToListAsync(cancellationToken))
        {
            var layout = JsonSerializer.Deserialize<FormLayout>(form.LayoutJson, ProductDefinition.JsonOptions);
            foreach (var control in layout?.Controls() ?? [])
            {
                Add(control.Lookup, $"form {form.Code}");
            }
        }

        foreach (var version in await unitOfWork.Session.Query<ProductVersion>().Where(p => p.Status != ProductVersionStatus.Retired).ToListAsync(cancellationToken))
        {
            ProductDefinition definition;
            try
            {
                definition = ProductDefinition.Parse(version.DesignJson ?? version.DefinitionJson);
            }
            catch (JsonException)
            {
                continue;
            }

            var label = $"{version.ProductCode} v{version.VersionNumber}";
            foreach (var name in definition.LookupNames())
            {
                Add(name, label);
            }
        }

        return usage;
    }

    private static string Normalise(string? code) => (code ?? string.Empty).Trim().ToLowerInvariant();

    private static string Json(LocalText text) => JsonSerializer.Serialize(text, ProductDefinition.JsonOptions);

    private static LocalText Name(CountryLookup lookup) => JsonSerializer.Deserialize<LocalText>(lookup.NameJson, ProductDefinition.JsonOptions) ?? [];

    internal static LocalText Label(CountryLookupItem item) => JsonSerializer.Deserialize<LocalText>(item.LabelJson, ProductDefinition.JsonOptions) ?? [];

    private Task AuditAsync(string actor, string action, string code, string? detail, CancellationToken cancellationToken) =>
        audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, action, AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(CountryLookup), TargetId: code, Reason: detail), cancellationToken);
}
