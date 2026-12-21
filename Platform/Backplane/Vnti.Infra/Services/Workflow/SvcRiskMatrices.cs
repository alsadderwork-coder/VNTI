using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Workflow;

public sealed record RiskMatrixView(Guid Id, string Code, int VersionNumber, WorkflowBlockStatus Status, RiskMatrixBody Body, string? ChangeNote, string CreatedBy, DateTimeOffset CreatedAt, string? SubmittedBy, DateTimeOffset? SubmittedAt, string? PublishedBy, DateTimeOffset? PublishedAt);

public sealed record RiskMatrixInput(string Code, RiskMatrixBody Body);

/// <summary>The Risk matrices page: every version of every matrix, and the latest published version of each code.</summary>
public sealed record RiskMatrixLibraryView(IReadOnlyList<RiskMatrixView> Versions, IReadOnlyList<RiskMatrixEntry> Published);

/// <summary>
/// ADR-069: this country's library of named risk matrices. A supervisor drafts a matrix, submits it with a change note,
/// and a second supervisor publishes it (dual control, as catalogue activities). A published version never changes.
/// Service versions pin and copy the matrix in when they are submitted (<see cref="RiskMatrices.Expand"/>).
/// </summary>
public sealed class SvcRiskMatrices(UnitOfWork unitOfWork, SvcAudit audit, NodeSettings node, TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions Json = ProductDefinition.JsonOptions;

    public async Task<RiskMatrixLibraryView> ListAsync(CancellationToken cancellationToken)
    {
        var all = await unitOfWork.Session.Query<RiskMatrixDefinition>().OrderBy(m => m.Code).ThenByDescending(m => m.VersionNumber).ToListAsync(cancellationToken);
        var published = all.Where(m => m.Status == WorkflowBlockStatus.Published).GroupBy(m => m.Code).Select(g => g.MaxBy(m => m.VersionNumber)!).Select(Entry).ToList();
        return new RiskMatrixLibraryView(all.Select(ToView).ToList(), published);
    }

    public async Task<RiskMatrixView> GetAsync(Guid id, CancellationToken cancellationToken) => ToView(await FindAsync(id, cancellationToken));

    /// <summary>A new matrix, or the next version of an existing code when its latest version is published.</summary>
    public async Task<RiskMatrixView> CreateDraftAsync(RiskMatrixInput input, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var code = (input.Code ?? string.Empty).Trim().ToUpperInvariant();
        Check(code, input.Body, submitting: false);
        var session = unitOfWork.Session;
        var latest = await session.Query<RiskMatrixDefinition>().Where(m => m.Code == code).OrderByDescending(m => m.VersionNumber).FirstOrDefaultAsync(cancellationToken);
        if (latest is { Status: WorkflowBlockStatus.Draft or WorkflowBlockStatus.AwaitingApproval })
        {
            throw ServiceProblemException.Conflict("draft-exists", $"version {latest.VersionNumber} of {code} is not published yet");
        }

        if (latest is null && await session.Query<RiskMatrixDefinition>().Select(m => m.Code).Distinct().CountAsync(cancellationToken) >= RiskMatrices.MaxMatrices)
        {
            throw ServiceProblemException.Conflict("too-many-matrices", $"a country keeps at most {RiskMatrices.MaxMatrices} risk matrices");
        }

        var matrix = RiskMatrixDefinition.Create(Guid.CreateVersion7(), node.CountryValue, code, (latest?.VersionNumber ?? 0) + 1,
            JsonSerializer.Serialize(input.Body.Name, Json), input.Body.Description?.Trim(), JsonSerializer.Serialize(input.Body.Matrix, Json), actor, timeProvider.GetUtcNow());
        await session.SaveAsync(matrix, cancellationToken);
        await AuditAsync(actor, "risk-matrix.draft-created", matrix, null, cancellationToken);
        return ToView(matrix);
    }

    public async Task<RiskMatrixView> UpdateDraftAsync(Guid id, RiskMatrixBody body, string actor, CancellationToken cancellationToken)
    {
        var matrix = await FindAsync(id, cancellationToken);
        if (matrix.Status != WorkflowBlockStatus.Draft)
        {
            throw ServiceProblemException.Conflict("not-draft", "only a draft changes");
        }

        Check(matrix.Code, body, submitting: false);
        matrix.NameJson = JsonSerializer.Serialize(body.Name, Json);
        matrix.Description = body.Description?.Trim();
        matrix.MatrixJson = JsonSerializer.Serialize(body.Matrix, Json);
        await AuditAsync(actor, "risk-matrix.draft-updated", matrix, null, cancellationToken);
        return ToView(matrix);
    }

    public async Task<RiskMatrixView> SubmitAsync(Guid id, string changeNote, string actor, CancellationToken cancellationToken)
    {
        RequireNote(changeNote);
        var matrix = await FindAsync(id, cancellationToken);
        if (matrix.Status != WorkflowBlockStatus.Draft)
        {
            throw ServiceProblemException.Conflict("not-draft", "only a draft is submitted");
        }

        Check(matrix.Code, Body(matrix), submitting: true);
        matrix.Status = WorkflowBlockStatus.AwaitingApproval;
        matrix.ChangeNote = changeNote.Trim();
        matrix.SubmittedBy = actor;
        matrix.SubmittedAt = timeProvider.GetUtcNow();
        await AuditAsync(actor, "risk-matrix.submitted", matrix, matrix.ChangeNote, cancellationToken);
        return ToView(matrix);
    }

    public async Task<RiskMatrixView> ApproveAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var matrix = await FindAsync(id, cancellationToken);
        if (matrix.Status != WorkflowBlockStatus.AwaitingApproval)
        {
            throw ServiceProblemException.Conflict("not-submitted", "only a submitted matrix is published");
        }

        if (matrix.SubmittedBy == actor)
        {
            await AuditAsync(actor, "risk-matrix.published", matrix, "approver submitted it", cancellationToken, AuditOutcomes.Denied);
            throw ServiceProblemException.Forbidden("dual-control", "a second supervisor must publish the matrix");
        }

        matrix.Status = WorkflowBlockStatus.Published;
        matrix.PublishedBy = actor;
        matrix.PublishedAt = timeProvider.GetUtcNow();
        await AuditAsync(actor, "risk-matrix.published", matrix, $"submitted by {matrix.SubmittedBy}", cancellationToken);
        return ToView(matrix);
    }

    public async Task<RiskMatrixView> ReturnAsync(Guid id, string reason, string actor, CancellationToken cancellationToken)
    {
        RequireNote(reason);
        var matrix = await FindAsync(id, cancellationToken);
        if (matrix.Status != WorkflowBlockStatus.AwaitingApproval)
        {
            throw ServiceProblemException.Conflict("not-submitted", "only a submitted matrix is returned");
        }

        matrix.Status = WorkflowBlockStatus.Draft;
        matrix.SubmittedBy = null;
        matrix.SubmittedAt = null;
        await AuditAsync(actor, "risk-matrix.returned", matrix, reason, cancellationToken);
        return ToView(matrix);
    }

    /// <summary>The published matrices the given workflows name, for pinning at submission (a version, or the latest when null).</summary>
    public async Task<Func<string, int?, (int Version, RiskMatrixSettings Matrix)?>> ResolverAsync(IEnumerable<WorkflowDefinition> workflows, CancellationToken cancellationToken)
    {
        var wanted = workflows.SelectMany(w => w.Steps).Where(s => s.RiskMatrix is not null).Select(s => s.RiskMatrix!).Distinct(StringComparer.Ordinal).ToList();
        var published = wanted.Count == 0
            ? []
            : await unitOfWork.Session.Query<RiskMatrixDefinition>().Where(m => wanted.Contains(m.Code) && m.Status == WorkflowBlockStatus.Published).ToListAsync(cancellationToken);
        return (code, version) => published.Where(m => m.Code == code && (version is null || m.VersionNumber == version)).MaxBy(m => m.VersionNumber) is { } found
            ? (found.VersionNumber, Body(found).Matrix)
            : null;
    }

    /// <summary>A published matrix, for a step that names one without a copy (the country screening workflow is not submitted with a service).</summary>
    public async Task<(int Version, RiskMatrixSettings Matrix)?> PublishedAsync(string code, int? version, CancellationToken cancellationToken)
    {
        var found = await unitOfWork.Session.Query<RiskMatrixDefinition>()
            .Where(m => m.Code == code && m.Status == WorkflowBlockStatus.Published && (version == null || m.VersionNumber == version))
            .OrderByDescending(m => m.VersionNumber).FirstOrDefaultAsync(cancellationToken);
        return found is null ? null : (found.VersionNumber, Body(found).Matrix);
    }

    public static RiskMatrixBody Body(RiskMatrixDefinition matrix) => new(
        JsonSerializer.Deserialize<LocalText>(matrix.NameJson, Json) ?? [],
        matrix.Description,
        JsonSerializer.Deserialize<RiskMatrixSettings>(matrix.MatrixJson, Json) ?? RiskMatrixSettings.Empty);

    private static void Check(string code, RiskMatrixBody? body, bool submitting)
    {
        var problems = RiskMatrices.Problems(code, body);
        if (body is null || problems.Any(p => p.StartsWith("the code", StringComparison.Ordinal)) || (submitting && problems.Count > 0))
        {
            throw ServiceProblemException.Invalid(submitting ? "risk-matrix-invalid" : "risk-matrix", string.Join("; ", problems));
        }
    }

    private static void RequireNote(string note)
    {
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length is < 3 or > 1000)
        {
            throw ServiceProblemException.Invalid("change-note", "say what changed, 3 to 1000 characters");
        }
    }

    /// <summary>Deletes a draft version (Ahmad 21 Dec 2026); a submitted or published version is kept.</summary>
    public async Task DeleteDraftAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var item = await FindAsync(id, cancellationToken);
        if (item.Status != WorkflowBlockStatus.Draft)
        {
            throw ServiceProblemException.Conflict("not-draft", "only a draft is deleted");
        }

        await unitOfWork.Session.DeleteAsync(item, cancellationToken);
        await AuditAsync(actor, "risk-matrix.draft-deleted", item, null, cancellationToken);
    }

    private async Task<RiskMatrixDefinition> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await unitOfWork.Session.GetAsync<RiskMatrixDefinition>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("risk matrix");

    private Task AuditAsync(string actor, string action, RiskMatrixDefinition matrix, string? reason, CancellationToken cancellationToken, string outcome = AuditOutcomes.Succeeded) =>
        audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, action, outcome, node.CountryValue, TargetType: nameof(RiskMatrixDefinition), TargetId: $"{matrix.Code} v{matrix.VersionNumber}", Reason: reason), cancellationToken);

    private static RiskMatrixEntry Entry(RiskMatrixDefinition m)
    {
        var body = Body(m);
        return new RiskMatrixEntry(m.Code, m.VersionNumber, body.Name, body.Description, body.Matrix.All.Count, body.Matrix.Size);
    }

    private static RiskMatrixView ToView(RiskMatrixDefinition m) =>
        new(m.Id, m.Code, m.VersionNumber, m.Status, Body(m), m.ChangeNote, m.CreatedBy, m.CreatedAt, m.SubmittedBy, m.SubmittedAt, m.PublishedBy, m.PublishedAt);
}
