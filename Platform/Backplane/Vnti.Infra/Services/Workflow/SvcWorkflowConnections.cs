using System.Text.RegularExpressions;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Security;
using Vnti.Infra.Services.Audit;

namespace Vnti.Infra.Services.Workflow;

/// <summary>What an administrator proposes for a connection. A null secret keeps the one in force unless <see cref="ClearSecret"/> is set.</summary>
public sealed record WorkflowConnectionInput(string BaseUrl, string? AllowedHost, string? Description, string? AuthHeader, string? AuthScheme, string? Secret, bool ClearSecret, int TimeoutSeconds, string Reason, bool PersonalData = false);

public sealed record WorkflowConnectionDetails(string BaseUrl, string AllowedHost, string? Description, string? AuthHeader, string? AuthScheme, bool SecretConfigured, int TimeoutSeconds, bool PersonalData = false);

public sealed record WorkflowConnectionChangeView(Guid Id, string Name, bool Removal, WorkflowConnectionDetails Details, bool SecretChanged, string Reason, string ProposedBy, DateTimeOffset ProposedAt, AdapterSettingStatus Status, string? DecidedBy, DateTimeOffset? DecidedAt, string? DecisionNote);

/// <summary>One connection on the Connections page: where it is defined, what is in force, what awaits approval.</summary>
public sealed record WorkflowConnectionAdminView(string Name, string Source, WorkflowConnectionDetails? Current, string? Problem, WorkflowConnectionChangeView? Pending, IReadOnlyList<WorkflowConnectionChangeView> History);

/// <summary>
/// OP item 26: workflow connections managed in the government portal. One administrator proposes adding, changing
/// or removing a connection with a reason; a different administrator applies or rejects it (dual control). The
/// secret is encrypted with the deployment's field key and never returned. Deployment connections
/// (Workflow:Connections) are listed read-only and their names cannot be taken. Every step is audited.
/// </summary>
public sealed partial class SvcWorkflowConnections(UnitOfWork unitOfWork, SvcAudit audit, SvcWorkflowHttp http, WorkflowConnectionOptions options, WorkflowConnectionsCache cache, FieldProtector protector, TimeProvider timeProvider)
{
    public const int MaxSecretLength = 4096;
    private const int HistoryLength = 10;

    [GeneratedRegex("^[a-z][a-z0-9-]{1,39}$")]
    private static partial Regex NamePattern();

    [GeneratedRegex("^[A-Za-z0-9-]{1,64}$")]
    private static partial Regex HeaderPattern();

    [GeneratedRegex("^[A-Za-z0-9-]{1,20}$")]
    private static partial Regex SchemePattern();

    public async Task<IReadOnlyList<WorkflowConnectionAdminView>> ListAsync(CancellationToken cancellationToken)
    {
        var changes = await unitOfWork.Session.Query<WorkflowConnectionChange>().OrderByDescending(c => c.ProposedAt).ToListAsync(cancellationToken);
        var views = (await http.ConnectionsAsync(cancellationToken)).ToDictionary(v => v.Name, StringComparer.Ordinal);
        var result = new List<WorkflowConnectionAdminView>();
        foreach (var (name, connection) in options.Connections.OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            var host = Uri.TryCreate(connection.BaseUrl, UriKind.Absolute, out var uri) ? uri.Host : string.Empty;
            result.Add(new WorkflowConnectionAdminView(name, WorkflowConnectionSources.Deployment,
                new WorkflowConnectionDetails(connection.BaseUrl, host, connection.Description, connection.AuthHeader, connection.AuthScheme, !string.IsNullOrEmpty(connection.Secret), connection.TimeoutSeconds, connection.PersonalData),
                views.GetValueOrDefault(name)?.Problem, null, []));
        }

        foreach (var group in changes.GroupBy(c => c.Name).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var applied = group.FirstOrDefault(c => c.Status == AdapterSettingStatus.Applied && !c.Removal);
            var pending = group.FirstOrDefault(c => c.Status == AdapterSettingStatus.Proposed);
            if (applied is null && pending is null)
            {
                continue;
            }

            result.Add(new WorkflowConnectionAdminView(group.Key, WorkflowConnectionSources.Portal, applied is null ? null : Details(applied),
                applied is null ? null : views.GetValueOrDefault(group.Key)?.Problem,
                pending is null ? null : View(pending, group.FirstOrDefault(c => c.Status == AdapterSettingStatus.Applied)),
                group.Where(c => c.Status != AdapterSettingStatus.Proposed).Take(HistoryLength).Select(c => View(c, null)).ToList()));
        }

        return result;
    }

    public async Task<WorkflowConnectionChangeView> ProposeAsync(string name, WorkflowConnectionInput input, string actor, CancellationToken cancellationToken)
    {
        name = (name ?? string.Empty).Trim();
        if (!NamePattern().IsMatch(name))
        {
            throw ServiceProblemException.Invalid("name", "a name of 2 to 40 lower-case letters, digits or hyphens, starting with a letter");
        }

        if (http.IsDeploymentName(name))
        {
            throw ServiceProblemException.Conflict("deployment-connection", "this name is a connection of the deployment configuration and cannot be changed here");
        }

        var reason = Reason(input.Reason);
        if (!Uri.TryCreate(input.BaseUrl?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http") || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw ServiceProblemException.Invalid("baseUrl", "an absolute http(s) address without user, query or fragment is required");
        }

        var allowedHost = string.IsNullOrWhiteSpace(input.AllowedHost) ? uri.Host : input.AllowedHost.Trim();
        if (http.HostProblem(uri, allowedHost, portalConnection: true) is { } problem)
        {
            throw ServiceProblemException.Invalid("allowedHost", problem);
        }

        var header = Optional(input.AuthHeader);
        var scheme = Optional(input.AuthScheme);
        if (header is not null && !HeaderPattern().IsMatch(header))
        {
            throw ServiceProblemException.Invalid("authHeader", "a header name of letters, digits and hyphens");
        }

        if (scheme is not null && (header is null || !SchemePattern().IsMatch(scheme)))
        {
            throw ServiceProblemException.Invalid("authScheme", "a scheme needs a header and is letters, digits and hyphens");
        }

        if (input.TimeoutSeconds is < 1 or > 60)
        {
            throw ServiceProblemException.Invalid("timeoutSeconds", "timeout must be between 1 and 60 seconds");
        }

        var description = Optional(input.Description);
        if (description is { Length: > 500 })
        {
            throw ServiceProblemException.Invalid("description", "at most 500 characters");
        }

        var session = unitOfWork.Session;
        await RequireNoPendingAsync(name, cancellationToken);
        var current = await session.Query<WorkflowConnectionChange>().SingleOrDefaultAsync(c => c.Name == name && c.Status == AdapterSettingStatus.Applied, cancellationToken);
        string? secret;
        if (!string.IsNullOrEmpty(input.Secret))
        {
            if (input.Secret.Length > MaxSecretLength || header is null)
            {
                throw ServiceProblemException.Invalid("secret", header is null ? "a secret needs a header to carry it" : $"at most {MaxSecretLength} characters");
            }

            secret = protector.Protect(input.Secret);
        }
        else
        {
            secret = input.ClearSecret || header is null ? null : current is { Removal: false } ? current.SecretProtected : null;
        }

        var change = WorkflowConnectionChange.Propose(Guid.CreateVersion7(), name, false, uri.ToString().TrimEnd('/'), allowedHost.ToLowerInvariant(), description, header, scheme, secret, input.TimeoutSeconds, input.PersonalData, reason, actor, timeProvider.GetUtcNow());
        await session.SaveAsync(change, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "workflow-connection.proposed", AuditOutcomes.Succeeded, TargetType: nameof(WorkflowConnectionChange), TargetId: change.Id.ToString(), Reason: $"{name}: {uri.Host}{(input.Secret is { Length: > 0 } ? ", new secret" : string.Empty)}{(input.PersonalData ? ", may receive personal data" : string.Empty)}: {reason}"), cancellationToken);
        return View(change, current);
    }

    public async Task<WorkflowConnectionChangeView> ProposeRemovalAsync(string name, string reasonText, string actor, CancellationToken cancellationToken)
    {
        var reason = Reason(reasonText);
        var session = unitOfWork.Session;
        var current = await session.Query<WorkflowConnectionChange>().SingleOrDefaultAsync(c => c.Name == name && c.Status == AdapterSettingStatus.Applied && !c.Removal, cancellationToken)
            ?? throw ServiceProblemException.NotFound("workflow connection");
        await RequireNoPendingAsync(name, cancellationToken);
        var change = WorkflowConnectionChange.Propose(Guid.CreateVersion7(), name, true, current.BaseUrl, current.AllowedHost, current.Description, null, null, null, current.TimeoutSeconds, false, reason, actor, timeProvider.GetUtcNow());
        await session.SaveAsync(change, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "workflow-connection.removal-proposed", AuditOutcomes.Succeeded, TargetType: nameof(WorkflowConnectionChange), TargetId: change.Id.ToString(), Reason: $"{name}: {reason}"), cancellationToken);
        return View(change, current);
    }

    /// <summary>A different administrator applies the change; anyone with the permission may reject it, the proposer included.</summary>
    public async Task<WorkflowConnectionChangeView> DecideAsync(Guid changeId, bool approve, string? note, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var change = await session.GetAsync<WorkflowConnectionChange>(changeId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("workflow connection change");
        if (change.Status != AdapterSettingStatus.Proposed)
        {
            throw ServiceProblemException.Conflict("not-pending", "this change has already been decided");
        }

        if (approve && string.Equals(change.ProposedBy, actor, StringComparison.Ordinal))
        {
            await audit.AppendAsync(session, new AuditEntry(actor, "workflow-connection.applied", AuditOutcomes.Denied, TargetType: nameof(WorkflowConnectionChange), TargetId: change.Id.ToString(), Reason: "approver is the proposer"), cancellationToken);
            throw ServiceProblemException.Forbidden("dual-control", "a second administrator must approve the change");
        }

        if (approve)
        {
            foreach (var old in await session.Query<WorkflowConnectionChange>().Where(c => c.Name == change.Name && c.Status == AdapterSettingStatus.Applied).ToListAsync(cancellationToken))
            {
                old.Status = AdapterSettingStatus.Superseded;
            }

            // The superseded row must reach the database before the new one takes the applied slot.
            await session.FlushAsync(cancellationToken);
        }

        change.Status = approve ? AdapterSettingStatus.Applied : AdapterSettingStatus.Rejected;
        change.DecidedBy = actor;
        change.DecidedAt = timeProvider.GetUtcNow();
        change.DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, 1000)];
        var action = !approve ? "workflow-connection.rejected" : change.Removal ? "workflow-connection.removed" : "workflow-connection.applied";
        await audit.AppendAsync(session, new AuditEntry(actor, action, AuditOutcomes.Succeeded, TargetType: nameof(WorkflowConnectionChange), TargetId: change.Id.ToString(), Reason: $"{change.Name}, proposed by {change.ProposedBy}"), cancellationToken);
        unitOfWork.AfterCommit(_ => cache.InvalidateAsync());
        return View(change, null);
    }

    private async Task RequireNoPendingAsync(string name, CancellationToken cancellationToken)
    {
        if (await unitOfWork.Session.Query<WorkflowConnectionChange>().AnyAsync(c => c.Name == name && c.Status == AdapterSettingStatus.Proposed, cancellationToken))
        {
            throw ServiceProblemException.Conflict("change-pending", "a change to this connection is already awaiting approval");
        }
    }

    private static string Reason(string? text)
    {
        var reason = text?.Trim() ?? string.Empty;
        return reason.Length is < 3 or > 1000 ? throw ServiceProblemException.Invalid("reason", "a reason of 3 to 1000 characters is required") : reason;
    }

    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static WorkflowConnectionDetails Details(WorkflowConnectionChange c) =>
        new(c.BaseUrl, c.AllowedHost, c.Description, c.AuthHeader, c.AuthScheme, !string.IsNullOrEmpty(c.SecretProtected), c.TimeoutSeconds, c.PersonalData);

    private static WorkflowConnectionChangeView View(WorkflowConnectionChange c, WorkflowConnectionChange? current) =>
        new(c.Id, c.Name, c.Removal, Details(c), !string.Equals(c.SecretProtected, current?.SecretProtected, StringComparison.Ordinal), c.Reason, c.ProposedBy, c.ProposedAt, c.Status, c.DecidedBy, c.DecidedAt, c.DecisionNote);
}
