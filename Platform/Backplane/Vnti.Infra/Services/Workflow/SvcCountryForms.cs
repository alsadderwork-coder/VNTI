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
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Workflow;

public sealed record CountryFormSummary(string Code, LocalText Name, string? Description, int Fields, IReadOnlyList<string> UsedBy, string UpdatedBy, DateTimeOffset UpdatedAt);

public sealed record CountryFormView(string Code, LocalText Name, string? Description, FormLayout Layout, IReadOnlyList<string> UsedBy, string CreatedBy, DateTimeOffset CreatedAt, string UpdatedBy, DateTimeOffset UpdatedAt, int Version);

public sealed record CountryFormInput(LocalText Name, string? Description, FormLayout Layout, int? Version = null, string? Language = null);

/// <summary>
/// ADR-059: this country's forms library (as AMAN's Forms in system configuration). Forms change freely: a service
/// version copies the layout in when it is submitted for publication, and that copy is what travellers fill in.
/// </summary>
public sealed class SvcCountryForms(UnitOfWork unitOfWork, SvcAudit audit, NodeSettings node, SvcCountryLookups lookups, TimeProvider timeProvider)
{
    public const int MaxForms = 200;

    public async Task<IReadOnlyList<CountryFormSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var forms = await unitOfWork.Session.Query<CountryForm>().OrderBy(f => f.Code).ToListAsync(cancellationToken);
        var usage = await UsageAsync(cancellationToken);
        return forms.Select(f => new CountryFormSummary(f.Code, Name(f), f.Description, Layout(f).Controls().Count(c => c.Kind != FormControlKinds.Heading),
            usage.GetValueOrDefault(f.Code) ?? [], f.UpdatedBy, f.UpdatedAt)).ToList();
    }

    public async Task<CountryFormView> GetAsync(string code, CancellationToken cancellationToken)
    {
        var form = await FindAsync(code, cancellationToken) ?? throw ServiceProblemException.NotFound("form");
        return ToView(form, (await UsageAsync(cancellationToken)).GetValueOrDefault(form.Code) ?? []);
    }

    /// <summary>Creates the form, or saves it when it exists (with the version the editor loaded, when given).</summary>
    /// <summary>
    /// The form an information request carries, copied as it is now with the service's language and lookups; null
    /// when no code is given or the form was removed from the library (the question is then asked without it).
    /// </summary>
    public async Task<InformationForm?> InformationFormAsync(string? code, ProductDefinition definition, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        try
        {
            var form = await GetAsync(code, cancellationToken);

            // ADR-072: the form's lists take the library's active items now; the service's own copy only for a lookup the library lacks.
            var named = form.Layout.Controls().Where(c => c.Kind == FormControlKinds.ComboList).Select(c => c.Lookup);
            var resolved = Lookup.Resolve(definition.Lookups, named, await lookups.ActiveAsync(cancellationToken));
            return new InformationForm(form.Code, form.Name, form.Layout, definition.ContentLanguage, resolved);
        }
        catch (ServiceProblemException)
        {
            return null;
        }
    }

    public async Task<CountryFormView> SaveAsync(string code, CountryFormInput input, string actor, CancellationToken cancellationToken)
    {
        code = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (!ApplicantForms.IsFormCode(code))
        {
            throw ServiceProblemException.Invalid("code", "a form code is 2 to 40 capital letters, digits or '-', starting with a letter");
        }

        ArgumentNullException.ThrowIfNull(input);
        var problems = ApplicantForms.LibraryProblems(input.Name, input.Layout, input.Language).ToList();
        if (input.Description is { Length: > 500 })
        {
            problems.Add("description: at most 500 characters");
        }

        if (problems.Count > 0)
        {
            throw ServiceProblemException.Invalid("form-invalid", string.Join("; ", problems));
        }

        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        var nameJson = JsonSerializer.Serialize(input.Name, ProductDefinition.JsonOptions);
        var layoutJson = JsonSerializer.Serialize(input.Layout with { Version = 1 }, ProductDefinition.JsonOptions);
        var form = await FindAsync(code, cancellationToken);
        if (form is null)
        {
            if (await session.Query<CountryForm>().CountAsync(cancellationToken) >= MaxForms)
            {
                throw ServiceProblemException.Conflict("too-many-forms", $"a country keeps at most {MaxForms} forms");
            }

            form = CountryForm.Create(Guid.CreateVersion7(), node.CountryValue, code, nameJson, input.Description?.Trim(), layoutJson, actor, now);
            await session.SaveAsync(form, cancellationToken);
            await AuditAsync(actor, "form.created", code, cancellationToken);
        }
        else
        {
            if (input.Version is { } loaded && loaded != form.Version)
            {
                throw ServiceProblemException.Conflict("form-changed", "someone else saved this form since you opened it: reload it");
            }

            form.NameJson = nameJson;
            form.Description = input.Description?.Trim();
            form.LayoutJson = layoutJson;
            form.UpdatedBy = actor;
            form.UpdatedAt = now;
            await AuditAsync(actor, "form.updated", code, cancellationToken);
        }

        await session.FlushAsync(cancellationToken);
        return ToView(form, (await UsageAsync(cancellationToken)).GetValueOrDefault(code) ?? []);
    }

    /// <summary>Deletes a form no draft service names. Submitted and published versions keep their own copy.</summary>
    public async Task DeleteAsync(string code, string actor, CancellationToken cancellationToken)
    {
        var form = await FindAsync(code, cancellationToken) ?? throw ServiceProblemException.NotFound("form");
        if ((await UsageAsync(cancellationToken, draftsOnly: true)).GetValueOrDefault(form.Code) is { Count: > 0 } drafts)
        {
            throw ServiceProblemException.Conflict("form-in-use", $"remove the form from {string.Join(", ", drafts)} first");
        }

        await unitOfWork.Session.DeleteAsync(form, cancellationToken);
        await AuditAsync(actor, "form.deleted", form.Code, cancellationToken);
    }

    /// <summary>
    /// Copies the library layout and name into each form a service design names (ADR-059), as blocks are copied in
    /// (ADR-038 C7). Returns the forms and the codes the library no longer has.
    /// </summary>
    public async Task<(IReadOnlyList<ApplicantForm>? Forms, IReadOnlyList<string> Missing)> ResolveAsync(IReadOnlyList<ApplicantForm>? forms, CancellationToken cancellationToken)
    {
        if (forms is not { Count: > 0 })
        {
            return (forms, []);
        }

        var codes = forms.Select(f => f.Code).Distinct(StringComparer.Ordinal).ToList();
        var library = (await unitOfWork.Session.Query<CountryForm>().Where(f => codes.Contains(f.Code)).ToListAsync(cancellationToken)).ToDictionary(f => f.Code, StringComparer.Ordinal);
        var missing = codes.Where(c => !library.ContainsKey(c)).ToList();
        var resolved = forms.Select(f => library.TryGetValue(f.Code, out var form) ? f with { Name = Name(form), Layout = Layout(form) } : f with { Name = null, Layout = null }).ToList();
        return (resolved, missing);
    }

    /// <summary>Which services name each form: product code and version, draft versions only when asked.</summary>
    private async Task<Dictionary<string, List<string>>> UsageAsync(CancellationToken cancellationToken, bool draftsOnly = false)
    {
        var versions = await unitOfWork.Session.Query<ProductVersion>()
            .Where(p => draftsOnly ? p.Status == ProductVersionStatus.Draft : p.Status != ProductVersionStatus.Retired)
            .ToListAsync(cancellationToken);
        var usage = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var version in versions)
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

            foreach (var form in definition.Forms ?? [])
            {
                if (!usage.TryGetValue(form.Code, out var list))
                {
                    usage[form.Code] = list = [];
                }

                list.Add($"{version.ProductCode} v{version.VersionNumber}");
            }
        }

        return usage;
    }

    private async Task<CountryForm?> FindAsync(string code, CancellationToken cancellationToken)
    {
        var key = (code ?? string.Empty).Trim().ToUpperInvariant();
        return await unitOfWork.Session.Query<CountryForm>().Where(f => f.Code == key).SingleOrDefaultAsync(cancellationToken);
    }

    private static LocalText Name(CountryForm form) => JsonSerializer.Deserialize<LocalText>(form.NameJson, ProductDefinition.JsonOptions) ?? [];

    private static FormLayout Layout(CountryForm form) => JsonSerializer.Deserialize<FormLayout>(form.LayoutJson, ProductDefinition.JsonOptions) ?? new FormLayout([]);

    private static CountryFormView ToView(CountryForm f, IReadOnlyList<string> usedBy) =>
        new(f.Code, Name(f), f.Description, Layout(f), usedBy, f.CreatedBy, f.CreatedAt, f.UpdatedBy, f.UpdatedAt, f.Version);

    private Task AuditAsync(string actor, string action, string code, CancellationToken cancellationToken) =>
        audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, action, AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(CountryForm), TargetId: code), cancellationToken);
}
