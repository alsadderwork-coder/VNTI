using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Common;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Settings;

namespace Vnti.Infra.Services.Authorisations;

/// <summary>
/// OP item 24: the Authorisations list. Number is the authorisation or application number, exact; passport is exact;
/// name is the exact full name or surname (protected lookups of the application). The range is the issue day, local.
/// </summary>
public sealed record AuthorisationQuery(
    string? From = null,
    string? To = null,
    AuthorisationStatus? Status = null,
    string? Number = null,
    string? Passport = null,
    string? Name = null,
    bool PendingOnly = false,
    int Page = 1,
    int Size = 50);

/// <summary>
/// OP items 20 to 23: suspend, revoke or reinstate with a reason from the country's lookup and an optional note.
/// <paramref name="SuspendedUntil"/> is a local day: the suspension ends when that day is over.
/// </summary>
public sealed record AuthorisationStatusInput(AuthorisationStatus Status, string ReasonCode, string? Note = null, DateOnly? SuspendedUntil = null);

/// <summary>ADR-094: an action this person can take on the approval, and whether it applies at once or waits for a supervisor.</summary>
public sealed record ApprovalActionView(string Action, string Rule);

public sealed record ApprovalActionsView(IReadOnlyList<ApprovalActionView> Actions, PendingRequestView? Pending = null, bool CanApprove = false, bool CanDecline = false, bool CanWithdraw = false);

/// <summary>What a status request did: applied at once, or waiting for a supervisor.</summary>
public sealed record AuthorisationStatusOutcome(AuthorisationStatus Status, bool PendingApproval);

public sealed partial class SvcAuthorisations
{
    public const string Scheduler = "scheduler";
    public const string SuspensionEnded = "suspension-ended";
    public const string NationalSystem = "national-system";
    private const int MaxNote = 1000;

    private static readonly LocalText NationalSystemLabel = LocalText.Of(("en", "The national authorisation system changed its record"), ("ar", "غيّر نظام التصاريح الوطني سجله"));

    public async Task<IReadOnlyList<AuthorisationView>> ListAsync(CancellationToken cancellationToken) =>
        (await ListPageAsync(new AuthorisationQuery(Size: 200), "system", cancellationToken)).Items;

    /// <summary>One page, newest first, with the total; size 1 to 200. A search by number, passport or name is audited.</summary>
    public async Task<(IReadOnlyList<AuthorisationView> Items, int Total)> ListPageAsync(AuthorisationQuery q, string actor, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.Size, 1, 200);
        var handling = (await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new CaseHandlingSettings();
        var range = DateRange.Parse(q.From, q.To, handling.Zone, timeProvider.GetUtcNow());
        var session = unitOfWork.Session;
        var query = session.Query<Authorisation>();
        if (!access.SeesAll)
        {
            // ADR-095: only the approvals of cases the person may see.
            var visible = access.Visible(session.Query<DestinationApplication>());
            query = query.Where(a => visible.Any(x => x.Id == a.ApplicationId));
        }

        if (range is not null)
        {
            query = query.Where(a => a.IssuedAt >= range.From && a.IssuedAt < range.To);
        }

        if (q.Status is not null)
        {
            query = query.Where(a => a.Status == q.Status);
        }

        if (q.PendingOnly)
        {
            query = query.Where(a => a.PendingBy != null);
        }

        var searched = new List<string>();
        var applications = session.Query<DestinationApplication>();
        if (!string.IsNullOrWhiteSpace(q.Number))
        {
            var number = q.Number.Trim().ToUpperInvariant();
            query = query.Where(a => a.AuthorisationNumber == number || applications.Any(x => x.Id == a.ApplicationId && x.ApplicationNumber == number));
            searched.Add($"number {number}");
        }

        var protector = caseStatus.Protector;
        if (!string.IsNullOrWhiteSpace(q.Passport))
        {
            var lookup = protector.Lookup(q.Passport.Trim());
            query = query.Where(a => a.DocumentNumberLookup == lookup);
            searched.Add($"passport lookup {lookup[..12]}");
        }

        if (!string.IsNullOrWhiteSpace(q.Name))
        {
            var lookup = SvcOwnHistory.NameLookupOf(protector, q.Name);
            query = query.Where(a => applications.Any(x => x.Id == a.ApplicationId && (x.NameLookup == lookup || x.SurnameLookup == lookup)));
            searched.Add($"name lookup {lookup[..12]}");
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(a => a.IssuedAt).ThenBy(a => a.Id).Skip((page - 1) * size).Take(size).ToListAsync(cancellationToken);
        if (searched.Count > 0)
        {
            await audit.AppendAsync(session, new AuditEntry(actor, "authorisations.searched", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), Reason: $"{string.Join("; ", searched)}; {total} found", Purpose: Core.Services.Messaging.MessagePurposes.AuthorisationMaintenance), cancellationToken);
        }

        var applicationIds = rows.Select(r => r.ApplicationId).ToList();
        var byId = (await session.Query<DestinationApplication>().Where(a => applicationIds.Contains(a.Id)).ToListAsync(cancellationToken)).ToDictionary(a => a.Id);
        var names = await staff.NamesAsync(rows.Select(r => r.PendingBy), cancellationToken);
        return (rows.Select(a =>
        {
            var application = byId.GetValueOrDefault(a.ApplicationId);
            return ToView(a, application?.ApplicationNumber ?? string.Empty) with
            {
                TravellerName = application is null || string.IsNullOrEmpty(application.ApplicantNameProtected) ? null : caseStatus.ApplicantName(application),
                PassportNumber = a.DocumentNumberProtected is { } number ? protector.Unprotect(number) : null,
                Pending = a.PendingBy is { } by
                    ? new PendingRequestView(a.PendingAction ?? StatusReason.Revoke, names[by], a.PendingAt ?? a.IssuedAt, a.PendingReasonCode ?? string.Empty, a.PendingNote, a.PendingUntil)
                    : null,
            };
        }).ToList(), total);
    }

    /// <summary>The reasons this country offers for each action (OP item 22).</summary>
    public async Task<IReadOnlyList<StatusReason>> ReasonsAsync(CancellationToken cancellationToken) =>
        ((await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new CaseHandlingSettings()).StatusReasonList;

    /// <summary>
    /// ADR-094: suspends, reinstates or revokes, at once or as a request a supervisor has to agree to, as Country settings
    /// say for an officer (may decide the application) and a supervisor (manages authorisations).
    /// </summary>
    public async Task<AuthorisationStatusOutcome> ChangeStatusAsync(Guid authorisationId, AuthorisationStatusInput input, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var action = ActionOf(input.Status);
        var note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        if (note is { Length: > MaxNote })
        {
            throw ServiceProblemException.Invalid("note", $"the note is at most {MaxNote} characters");
        }

        var handling = (await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new CaseHandlingSettings();
        var reason = handling.StatusReasonList.FirstOrDefault(r => r.Code == input.ReasonCode?.Trim())
            ?? throw ServiceProblemException.Invalid("reason-required", "choose a reason from the list");
        if (!reason.Actions.Contains(action))
        {
            throw ServiceProblemException.Invalid("reason-not-for-action", $"the reason '{reason.Code}' is not offered for {action}");
        }

        DateTimeOffset? suspendedUntil = null;
        if (input.SuspendedUntil is { } day)
        {
            if (input.Status != AuthorisationStatus.Suspended)
            {
                throw ServiceProblemException.Invalid("suspended-until", "an end date is only for a suspension");
            }

            var zone = handling.Zone;
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).DateTime);
            if (day <= today)
            {
                throw ServiceProblemException.Invalid("suspended-until-past", "the suspension must end after today");
            }

            var nextDay = day.AddDays(1).ToDateTime(TimeOnly.MinValue);
            suspendedUntil = new DateTimeOffset(nextDay, zone.GetUtcOffset(nextDay)).ToUniversalTime();
        }

        var (authorisation, application) = await LockedAsync(authorisationId, cancellationToken);
        var rule = RuleFor(handling, action, application.Nationality);
        if (rule == AfterApprovalSettings.NotAllowed)
        {
            await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "authorisation.status-changed", AuditOutcomes.Denied, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"{action}: not allowed for this person by Country settings"), cancellationToken);
            throw ServiceProblemException.Forbidden("action-not-allowed", $"this country does not let you {action} an authorisation");
        }

        if (authorisation.Status is AuthorisationStatus.Revoked or AuthorisationStatus.Expired)
        {
            throw ServiceProblemException.Conflict("final", "a revoked or expired authorisation cannot change");
        }

        if (input.Status == AuthorisationStatus.Active && authorisation.Status != AuthorisationStatus.Suspended)
        {
            throw ServiceProblemException.Conflict("not-suspended", "only a suspended authorisation can be reinstated");
        }

        if (authorisation.PendingBy is not null)
        {
            throw ServiceProblemException.Conflict("request-pending", "a request on this authorisation already waits for a supervisor");
        }

        if (rule == AfterApprovalSettings.AtOnce)
        {
            await ApplyAsync(authorisation, input.Status, reason.Code, reason.Label, note, suspendedUntil, actor, cancellationToken);
            return new AuthorisationStatusOutcome(input.Status, PendingApproval: false);
        }

        authorisation.PendingAction = action;
        authorisation.PendingBy = actor;
        authorisation.PendingAt = timeProvider.GetUtcNow();
        authorisation.PendingReasonCode = reason.Code;
        authorisation.PendingNote = note;
        authorisation.PendingUntil = suspendedUntil;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "authorisation.change-requested", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"{action}: {Describe(reason.Code, note)}", Purpose: Core.Services.Messaging.MessagePurposes.AuthorisationMaintenance), cancellationToken);
        // The people who can agree are told; nothing reaches the traveller, the border or an airline before they do.
        await staffNotifications.NotifyHoldersAsync(application, Core.Services.Security.Permissions.AuthorisationsManage, access.ReadPermissionOf(application.Nationality), $"approval-{action}-waiting",
            $"A request to {action} the approval of {application.ApplicationNumber} waits for a supervisor", actor, cancellationToken);
        return new AuthorisationStatusOutcome(authorisation.Status, PendingApproval: true);
    }

    /// <summary>
    /// ADR-094: a supervisor agrees to the waiting request, never to their own, unless they may do the same at once today:
    /// requests from before that rule can then still be confirmed by the supervisor who asked.
    /// </summary>
    public async Task ApproveRequestAsync(Guid authorisationId, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var (authorisation, application) = await LockedAsync(authorisationId, cancellationToken);
        if (authorisation.PendingBy is not { } requester || authorisation.PendingAction is not { } action)
        {
            throw ServiceProblemException.Conflict("no-request", "nothing is waiting for a supervisor");
        }

        var handling = (await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new CaseHandlingSettings();
        if (string.Equals(requester, actor, StringComparison.Ordinal) && handling.AfterApprovalRules.For(action, supervisor: true) != AfterApprovalSettings.AtOnce)
        {
            await audit.AppendAsync(session, new AuditEntry(actor, "authorisation.change-approved", AuditOutcomes.Denied, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: "the requester cannot approve their own request"), cancellationToken);
            throw ServiceProblemException.Forbidden("second-supervisor", "another supervisor must approve this request");
        }

        var status = action switch
        {
            StatusReason.Suspend => AuthorisationStatus.Suspended,
            StatusReason.Reinstate => AuthorisationStatus.Active,
            _ => AuthorisationStatus.Revoked,
        };
        if (authorisation.Status is AuthorisationStatus.Revoked or AuthorisationStatus.Expired || (status == AuthorisationStatus.Active && authorisation.Status != AuthorisationStatus.Suspended))
        {
            throw ServiceProblemException.Conflict("final", "the authorisation changed since; decline the request");
        }

        if (authorisation.PendingUntil is { } until && until <= timeProvider.GetUtcNow())
        {
            throw ServiceProblemException.Conflict("suspended-until-past", "the end date of this suspension has passed; decline the request");
        }

        var reasonCode = authorisation.PendingReasonCode ?? string.Empty;
        var note = authorisation.PendingNote;
        var pendingUntil = authorisation.PendingUntil;
        var label = handling.StatusReasonList.FirstOrDefault(r => r.Code == reasonCode)?.Label;
        await audit.AppendAsync(session, new AuditEntry(actor, "authorisation.change-approved", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"{action} requested by {requester}; {Describe(reasonCode, note)}", Purpose: Core.Services.Messaging.MessagePurposes.AuthorisationMaintenance), cancellationToken);
        ClearPending(authorisation);
        await ApplyAsync(authorisation, status, reasonCode, label, note, pendingUntil, actor, cancellationToken);
        await TellRequesterAsync(application, requester, actor, "approved", $"Your request to {action} the approval of {application.ApplicationNumber} was approved", cancellationToken);
    }

    /// <summary>The requester withdraws, or a supervisor declines, the waiting request; nothing else changes.</summary>
    public async Task CancelRequestAsync(Guid authorisationId, string actor, string? note, CancellationToken cancellationToken)
    {
        var (authorisation, application) = await LockedAsync(authorisationId, cancellationToken);
        if (authorisation.PendingBy is not { } requester)
        {
            throw ServiceProblemException.Conflict("no-request", "nothing is waiting for a supervisor");
        }

        var own = string.Equals(requester, actor, StringComparison.Ordinal);
        if (!own && !access.Holds(Core.Services.Security.Permissions.AuthorisationsManage))
        {
            throw ServiceProblemException.Forbidden("not-your-request", "only the person who asked, or a supervisor, can end this request");
        }

        var action = authorisation.PendingAction;
        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, MaxNote)];
        var what = $"{action} {(own ? "withdrawn by the requester" : "declined by a supervisor")}";
        ClearPending(authorisation);
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "authorisation.change-cancelled", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: text is null ? what : $"{what}: {text}", Purpose: Core.Services.Messaging.MessagePurposes.AuthorisationMaintenance), cancellationToken);
        await TellRequesterAsync(application, requester, actor, "declined", $"Your request to {action} the approval of {application.ApplicationNumber} was declined{(text is null ? string.Empty : $": {text}")}", cancellationToken);
    }

    /// <summary>
    /// ADR-094: what this person can do with the approval now: each action its status allows with the country's rule, and what
    /// waits. The pages show their buttons from this; every action is checked again when it is done.
    /// </summary>
    public async Task<ApprovalActionsView> ActionsAsync(Authorisation authorisation, string nationality, string actor, CancellationToken cancellationToken)
    {
        var handling = (await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new CaseHandlingSettings();
        var supervisor = access.Holds(Core.Services.Security.Permissions.AuthorisationsManage);
        if (authorisation.PendingBy is { } requester)
        {
            var own = string.Equals(requester, actor, StringComparison.Ordinal);
            var names = await staff.NamesAsync([requester], cancellationToken);
            return new ApprovalActionsView([], new PendingRequestView(authorisation.PendingAction ?? StatusReason.Revoke, names[requester], authorisation.PendingAt ?? authorisation.IssuedAt, authorisation.PendingReasonCode ?? string.Empty, authorisation.PendingNote, authorisation.PendingUntil),
                CanApprove: supervisor && (!own || handling.AfterApprovalRules.For(authorisation.PendingAction ?? StatusReason.Revoke, supervisor: true) == AfterApprovalSettings.AtOnce),
                CanDecline: supervisor && !own,
                CanWithdraw: own);
        }

        string[] possible = authorisation.Status switch
        {
            AuthorisationStatus.Active or AuthorisationStatus.RequiresRelink => [StatusReason.Suspend, StatusReason.Revoke],
            AuthorisationStatus.Suspended => [StatusReason.Reinstate, StatusReason.Suspend, StatusReason.Revoke],
            _ => [],
        };
        return new ApprovalActionsView([.. possible.Select(a => new ApprovalActionView(a, RuleFor(handling, a, nationality))).Where(a => a.Rule != AfterApprovalSettings.NotAllowed)]);
    }

    /// <summary>The rule for this person: the supervisor's when they manage authorisations, else the officer's when they may decide this kind of case.</summary>
    private string RuleFor(CaseHandlingSettings handling, string action, string nationality) =>
        access.Holds(Core.Services.Security.Permissions.AuthorisationsManage) ? handling.AfterApprovalRules.For(action, supervisor: true)
        : access.MayDecide(nationality) ? handling.AfterApprovalRules.For(action, supervisor: false)
        : AfterApprovalSettings.NotAllowed;

    private static string ActionOf(AuthorisationStatus status) => status switch
    {
        AuthorisationStatus.Suspended => StatusReason.Suspend,
        AuthorisationStatus.Revoked => StatusReason.Revoke,
        AuthorisationStatus.Active => StatusReason.Reinstate,
        _ => throw ServiceProblemException.Invalid("bad-status", "officers may revoke, suspend or reinstate"),
    };

    /// <summary>The authorisation, locked, with its application; not found for somebody who may not see this kind of case (ADR-095).</summary>
    private async Task<(Authorisation Authorisation, DestinationApplication Application)> LockedAsync(Guid authorisationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var authorisation = await session.GetAsync<Authorisation>(authorisationId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("authorisation");
        var application = await session.GetAsync<DestinationApplication>(authorisation.ApplicationId, cancellationToken);
        access.Require(application.Nationality);
        return (authorisation, application);
    }

    private Task TellRequesterAsync(DestinationApplication application, string requester, string actor, string outcome, string message, CancellationToken cancellationToken) =>
        string.Equals(requester, actor, StringComparison.Ordinal) ? Task.CompletedTask
            : staffNotifications.TellAsync(application, requester, $"approval-request-{outcome}", message, cancellationToken);

    /// <summary>OP item 23: suspensions whose end date passed, for the scheduler.</summary>
    public async Task<IReadOnlyList<Guid>> DueReinstatementsAsync(int batch, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return await unitOfWork.Session.Query<Authorisation>()
            .Where(a => a.Status == AuthorisationStatus.Suspended && a.SuspendedUntil != null && a.SuspendedUntil <= now)
            .OrderBy(a => a.SuspendedUntil).Select(a => a.Id).Take(batch).ToListAsync(cancellationToken);
    }

    /// <summary>OP item 23: the end date passed, so the authorisation is valid again (audited, the traveller is told).</summary>
    public async Task ReinstateDueAsync(Guid authorisationId, CancellationToken cancellationToken)
    {
        var authorisation = await unitOfWork.Session.GetAsync<Authorisation>(authorisationId, LockMode.Upgrade, cancellationToken);
        if (authorisation is null || authorisation.Status != AuthorisationStatus.Suspended || authorisation.SuspendedUntil is not { } until || until > timeProvider.GetUtcNow())
        {
            return;
        }

        if (authorisation.ValidUntil <= timeProvider.GetUtcNow())
        {
            return;
        }

        var handling = (await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new CaseHandlingSettings();
        var label = handling.StatusReasonList.FirstOrDefault(r => r.Code == SuspensionEnded)?.Label
            ?? StatusReason.Defaults.First(r => r.Code == SuspensionEnded).Label;
        await ApplyAsync(authorisation, AuthorisationStatus.Active, SuspensionEnded, label, null, null, Scheduler, cancellationToken);
    }

    /// <summary>
    /// The national ETA or eVisa system revoked (or suspended) its record (ADR-033 R2). The linked VNTI authorisation
    /// follows at once with reason national-system: the national record is the legal one, so no second approval applies.
    /// An unknown reference changes nothing.
    /// </summary>
    public async Task<bool> NationalRevocationAsync(SvcNationalAuthorisation national, NationalRevocationInput input, CancellationToken cancellationToken)
    {
        var status = input.Status?.ToLowerInvariant() switch
        {
            "revoked" => AuthorisationStatus.Revoked,
            "suspended" => AuthorisationStatus.Suspended,
            _ => throw ServiceProblemException.Invalid("status", "status must be revoked or suspended"),
        };
        var found = await national.FindByReferenceAsync(input.Reference, cancellationToken);
        if (found is null)
        {
            return false;
        }

        if (found.Status == AuthorisationStatus.Revoked || found.Status == status)
        {
            return true;
        }

        var authorisation = await unitOfWork.Session.GetAsync<Authorisation>(found.Id, LockMode.Upgrade, cancellationToken);
        if (authorisation is null || authorisation.Status is AuthorisationStatus.Revoked or AuthorisationStatus.Expired)
        {
            return true;
        }

        var note = string.IsNullOrWhiteSpace(input.Reason) ? null : input.Reason.Trim()[..Math.Min(input.Reason.Trim().Length, 500)];
        await ApplyAsync(authorisation, status, NationalSystem, NationalSystemLabel, note, null, SvcNationalAuthorisation.Actor, cancellationToken);
        return true;
    }

    private async Task ApplyAsync(Authorisation authorisation, AuthorisationStatus status, string reasonCode, LocalText? label, string? note, DateTimeOffset? suspendedUntil, string actor, CancellationToken cancellationToken)
    {
        authorisation.StatusReasonCode = reasonCode;
        authorisation.StatusNote = note;
        authorisation.SuspendedUntil = status == AuthorisationStatus.Suspended ? suspendedUntil : null;
        if (status == AuthorisationStatus.Revoked || (authorisation.PendingAction is { } waiting && waiting == ActionOf(status)))
        {
            // The scheduler or the national system did what somebody asked for, or ended it: nothing is left to agree to.
            ClearPending(authorisation);
        }

        await SetStatusAsync(authorisation, status, actor, Describe(reasonCode, note), cancellationToken);
        var offer = status == AuthorisationStatus.Active ? await wallet.CreateOfferAsync(authorisation, cancellationToken) : null;
        if (offer is null)
        {
            await wallet.WithdrawOffersAsync(authorisation.Id, cancellationToken);
        }

        var application = await unitOfWork.Session.GetAsync<DestinationApplication>(authorisation.ApplicationId, cancellationToken);
        var (travellerStatus, nextAction) = status switch
        {
            AuthorisationStatus.Revoked => (DraftStatus.Revoked, "The destination revoked your authorisation"),
            AuthorisationStatus.Suspended => (DraftStatus.Suspended, suspendedUntil is { } until
                ? $"The destination suspended your authorisation until {await LastDayAsync(until, cancellationToken):yyyy-MM-dd}"
                : "The destination suspended your authorisation"),
            _ => (DraftStatus.Granted, "Your authorisation is valid again"),
        };
        await caseStatus.NotifyHomeAsync(application, new StatusExtras(
            NextAction: nextAction,
            ReasonCode: reasonCode,
            ReasonLabel: label,
            CredentialJws: status == AuthorisationStatus.Active ? authorisation.CredentialJws : null,
            ValidUntil: authorisation.ValidUntil,
            TravellerStatus: travellerStatus,
            WalletOffer: offer?.Uri,
            WalletTxCode: offer?.TxCode,
            SuspendedUntil: status == AuthorisationStatus.Suspended && suspendedUntil is { } last ? await LastDayAsync(last, cancellationToken) : null,
            Reinstated: status == AuthorisationStatus.Active), cancellationToken);
        if (status == AuthorisationStatus.Active)
        {
            await trips.CheckAgainAfterSuspensionAsync(application, cancellationToken);
        }
        else
        {
            await trips.WithdrawClearanceAsync(application, status == AuthorisationStatus.Revoked ? TripChecks.ApprovalRevoked : TripChecks.ApprovalSuspended, cancellationToken);
        }
    }

    /// <summary>The last local day of a suspension that ends at <paramref name="end"/> (the start of the day after).</summary>
    private async Task<DateOnly> LastDayAsync(DateTimeOffset end, CancellationToken cancellationToken)
    {
        var zone = ((await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new CaseHandlingSettings()).Zone;
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(end.AddMinutes(-1), zone).DateTime);
    }

    private async Task SetStatusAsync(Authorisation authorisation, AuthorisationStatus status, string actor, string reason, CancellationToken cancellationToken)
    {
        authorisation.Status = status;
        var session = unitOfWork.Session;
        await session.SaveAsync(AuthorisationStatusEvent.Create(Guid.CreateVersion7(), authorisation.Id, status, actor, reason, timeProvider.GetUtcNow()), cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "authorisation.status-changed", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"{status}: {reason}"), cancellationToken);
        await border.MarkChangedAsync(authorisation, authorisation.ApplicationId.ToString(), cancellationToken);
    }

    private static void ClearPending(Authorisation authorisation)
    {
        authorisation.PendingAction = null;
        authorisation.PendingBy = null;
        authorisation.PendingAt = null;
        authorisation.PendingReasonCode = null;
        authorisation.PendingNote = null;
        authorisation.PendingUntil = null;
    }

    private static string Describe(string reasonCode, string? note) => note is null ? reasonCode : $"{reasonCode}: {note}";

    private static AuthorisationView ToView(Authorisation a, string applicationNumber) =>
        new(a.Id, a.AuthorisationNumber, a.ApplicationId, applicationNumber, a.ProductCode, a.Status, a.ValidFrom, a.ValidUntil, a.IssuedAt, BorderSyncView.Of(a), a.FastTrack, a.DocumentType, a.VisaEffect, NationalSyncView.Of(a), a.PartiallyVerified,
            StatusReasonCode: a.StatusReasonCode, StatusNote: a.StatusNote, SuspendedUntil: a.SuspendedUntil);
}
