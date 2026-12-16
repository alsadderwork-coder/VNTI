using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Integration;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Integrations;

public sealed record AdapterSettingInput(bool Enabled, int TimeoutSeconds, string Reason);

public sealed record AdapterSettingChangeView(Guid Id, string AdapterId, bool Enabled, int TimeoutSeconds, string Reason, string ProposedBy, DateTimeOffset ProposedAt, AdapterSettingStatus Status, string? DecidedBy, DateTimeOffset? DecidedAt, string? DecisionNote);

/// <summary>One adapter as the country administrator sees it: its declaration, the settings in force and any change awaiting approval.</summary>
public sealed record AdapterSettingsView(AdapterDeclaration Declaration, bool Enabled, int TimeoutSeconds, bool Overridden, AdapterSettingChangeView? Pending, IReadOnlyList<AdapterSettingChangeView> History);

/// <summary>
/// Adapter configuration from the portal (FR-ADM-001) under dual control (FR-AUD-010): one
/// administrator proposes switching an outbound adapter on or off or changing its timeout, with a
/// reason; a different administrator applies or rejects it. Endpoints and credentials stay in
/// deployment configuration and the secret manager. Every step is audited.
/// </summary>
public sealed class SvcAdapterSettings(UnitOfWork unitOfWork, SvcAudit audit, AdapterRegistry registry, AdapterSettingsCache cache, TimeProvider timeProvider)
{
    private const int HistoryLength = 10;

    public async Task<IReadOnlyList<AdapterSettingsView>> ListAsync(CancellationToken cancellationToken)
    {
        var changes = await unitOfWork.Session.Query<AdapterSettingChange>().OrderByDescending(c => c.ProposedAt).ToListAsync(cancellationToken);
        return registry.Declarations.Where(d => d.Direction == "outbound").Select(d =>
        {
            var mine = changes.Where(c => c.AdapterId == d.Id).ToList();
            var applied = mine.FirstOrDefault(c => c.Status == AdapterSettingStatus.Applied);
            var pending = mine.FirstOrDefault(c => c.Status == AdapterSettingStatus.Proposed);
            return new AdapterSettingsView(
                d,
                applied?.Enabled ?? true,
                applied?.TimeoutSeconds ?? d.TimeoutSeconds,
                applied is not null,
                pending is null ? null : View(pending),
                mine.Where(c => c.Status != AdapterSettingStatus.Proposed).Take(HistoryLength).Select(View).ToList());
        }).ToList();
    }

    public async Task<AdapterSettingChangeView> ProposeAsync(string adapterId, AdapterSettingInput input, string actor, CancellationToken cancellationToken)
    {
        if (!registry.Declarations.Any(d => d.Id == adapterId && d.Direction == "outbound"))
        {
            throw ServiceProblemException.NotFound("adapter");
        }

        var reason = input.Reason?.Trim() ?? string.Empty;
        if (reason.Length is < 3 or > 1000)
        {
            throw ServiceProblemException.Invalid("reason", "a reason of 3 to 1000 characters is required");
        }

        if (input.TimeoutSeconds is < 1 or > AdapterDeclaration.MaxTimeoutSeconds)
        {
            throw ServiceProblemException.Invalid("timeoutSeconds", $"timeout must be between 1 and {AdapterDeclaration.MaxTimeoutSeconds} seconds");
        }

        var session = unitOfWork.Session;
        if (await session.Query<AdapterSettingChange>().AnyAsync(c => c.AdapterId == adapterId && c.Status == AdapterSettingStatus.Proposed, cancellationToken))
        {
            throw ServiceProblemException.Conflict("change-pending", "a change to this adapter is already awaiting approval");
        }

        var change = AdapterSettingChange.Propose(Guid.CreateVersion7(), adapterId, input.Enabled, input.TimeoutSeconds, reason, actor, timeProvider.GetUtcNow());
        await session.SaveAsync(change, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "adapter-setting.proposed", AuditOutcomes.Succeeded, TargetType: nameof(AdapterSettingChange), TargetId: change.Id.ToString(), Reason: $"{adapterId}: {(input.Enabled ? "on" : "off")}, {input.TimeoutSeconds} s: {reason}"), cancellationToken);
        return View(change);
    }

    /// <summary>A different administrator applies the change; the one it replaces is kept as superseded.</summary>
    public async Task<AdapterSettingChangeView> DecideAsync(Guid changeId, bool approve, string? note, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var change = await session.GetAsync<AdapterSettingChange>(changeId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("adapter setting change");
        if (change.Status != AdapterSettingStatus.Proposed)
        {
            throw ServiceProblemException.Conflict("not-pending", "this change has already been decided");
        }

        if (approve && string.Equals(change.ProposedBy, actor, StringComparison.Ordinal))
        {
            await audit.AppendAsync(session, new AuditEntry(actor, "adapter-setting.applied", AuditOutcomes.Denied, TargetType: nameof(AdapterSettingChange), TargetId: change.Id.ToString(), Reason: "approver is the proposer"), cancellationToken);
            throw ServiceProblemException.Forbidden("dual-control", "a second administrator must approve the change");
        }

        var now = timeProvider.GetUtcNow();
        if (approve)
        {
            var current = await session.Query<AdapterSettingChange>().Where(c => c.AdapterId == change.AdapterId && c.Status == AdapterSettingStatus.Applied).ToListAsync(cancellationToken);
            foreach (var old in current)
            {
                old.Status = AdapterSettingStatus.Superseded;
            }

            // The superseded row must reach the database before the new one takes the applied slot.
            await session.FlushAsync(cancellationToken);
        }

        change.Status = approve ? AdapterSettingStatus.Applied : AdapterSettingStatus.Rejected;
        change.DecidedBy = actor;
        change.DecidedAt = now;
        change.DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        await audit.AppendAsync(session, new AuditEntry(actor, approve ? "adapter-setting.applied" : "adapter-setting.rejected", AuditOutcomes.Succeeded, TargetType: nameof(AdapterSettingChange), TargetId: change.Id.ToString(), Reason: $"{change.AdapterId}: {(change.Enabled ? "on" : "off")}, {change.TimeoutSeconds} s, proposed by {change.ProposedBy}"), cancellationToken);
        var adapterId = change.AdapterId;
        unitOfWork.AfterCommit(_ => cache.InvalidateAsync(adapterId));
        return View(change);
    }

    private static AdapterSettingChangeView View(AdapterSettingChange c) =>
        new(c.Id, c.AdapterId, c.Enabled, c.TimeoutSeconds, c.Reason, c.ProposedBy, c.ProposedAt, c.Status, c.DecidedBy, c.DecidedAt, c.DecisionNote);
}
