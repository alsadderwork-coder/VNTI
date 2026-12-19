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
    bool PendingRevocationOnly = false,
    int Page = 1,
    int Size = 50);

/// <summary>
/// OP items 20 to 23: suspend, revoke or reinstate with a reason from the country's lookup and an optional note.
/// <paramref name="SuspendedUntil"/> is a local day: the suspension ends when that day is over.
/// </summary>
public sealed record AuthorisationStatusInput(AuthorisationStatus Status, string ReasonCode, string? Note = null, DateOnly? SuspendedUntil = null);

/// <summary>What a status request did: applied at once, or (revocation) waiting for a second supervisor.</summary>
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
        if (range is not null)
        {
            query = query.Where(a => a.IssuedAt >= range.From && a.IssuedAt < range.To);
        }

        if (q.Status is not null)
        {
            query = query.Where(a => a.Status == q.Status);
        }

        if (q.PendingRevocationOnly)
        {
            query = query.Where(a => a.RevocationRequestedBy != null);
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
        var names = await staff.NamesAsync(rows.Select(r => r.RevocationRequestedBy), cancellationToken);
        return (rows.Select(a =>
        {
            var application = byId.GetValueOrDefault(a.ApplicationId);
            return ToView(a, application?.ApplicationNumber ?? string.Empty) with
            {
                TravellerName = application is null || string.IsNullOrEmpty(application.ApplicantNameProtected) ? null : caseStatus.ApplicantName(application),
                PassportNumber = a.DocumentNumberProtected is { } number ? protector.Unprotect(number) : null,
                PendingRevocation = a.RevocationRequestedBy is { } by
                    ? new PendingRevocationView(names[by], a.RevocationRequestedAt ?? a.IssuedAt, a.RevocationReasonCode ?? string.Empty, a.RevocationNote)
                    : null,
            };
        }).ToList(), total);
    }

    /// <summary>The reasons this country offers for each action (OP item 22).</summary>
    public async Task<IReadOnlyList<StatusReason>> ReasonsAsync(CancellationToken cancellationToken) =>
        ((await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new CaseHandlingSettings()).StatusReasonList;

    /// <summary>
    /// Suspends or reinstates at once; a revocation is only requested and waits for a second supervisor (OP item 21).
    /// </summary>
    public async Task<AuthorisationStatusOutcome> ChangeStatusAsync(Guid authorisationId, AuthorisationStatusInput input, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var action = input.Status switch
        {
            AuthorisationStatus.Suspended => StatusReason.Suspend,
            AuthorisationStatus.Revoked => StatusReason.Revoke,
            AuthorisationStatus.Active => StatusReason.Reinstate,
            _ => throw ServiceProblemException.Invalid("bad-status", "officers may revoke, suspend or reinstate"),
        };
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

        var session = unitOfWork.Session;
        var authorisation = await session.GetAsync<Authorisation>(authorisationId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("authorisation");
        if (authorisation.Status is AuthorisationStatus.Revoked or AuthorisationStatus.Expired)
        {
            throw ServiceProblemException.Conflict("final", "a revoked or expired authorisation cannot change");
        }

        if (input.Status == AuthorisationStatus.Active && authorisation.Status != AuthorisationStatus.Suspended)
        {
            throw ServiceProblemException.Conflict("not-suspended", "only a suspended authorisation can be reinstated");
        }

        if (input.Status == AuthorisationStatus.Revoked)
        {
            if (authorisation.RevocationRequestedBy is not null)
            {
                throw ServiceProblemException.Conflict("revocation-pending", "a revocation is already waiting for approval");
            }

            authorisation.RevocationRequestedBy = actor;
            authorisation.RevocationRequestedAt = timeProvider.GetUtcNow();
            authorisation.RevocationReasonCode = reason.Code;
            authorisation.RevocationNote = note;
            await audit.AppendAsync(session, new AuditEntry(actor, "authorisation.revocation-requested", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: Describe(reason.Code, note), Purpose: Core.Services.Messaging.MessagePurposes.AuthorisationMaintenance), cancellationToken);
            return new AuthorisationStatusOutcome(authorisation.Status, PendingApproval: true);
        }

        await ApplyAsync(authorisation, input.Status, reason.Code, reason.Label, note, suspendedUntil, actor, cancellationToken);
        return new AuthorisationStatusOutcome(input.Status, PendingApproval: false);
    }

    /// <summary>OP item 21: a second supervisor, never the one who asked, approves the pending revocation.</summary>
    public async Task ApproveRevocationAsync(Guid authorisationId, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var authorisation = await session.GetAsync<Authorisation>(authorisationId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("authorisation");
        if (authorisation.RevocationRequestedBy is not { } requester)
        {
            throw ServiceProblemException.Conflict("no-revocation", "no revocation is waiting for approval");
        }

        if (string.Equals(requester, actor, StringComparison.Ordinal))
        {
            await audit.AppendAsync(session, new AuditEntry(actor, "authorisation.revocation-approved", AuditOutcomes.Denied, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: "the requester cannot approve their own revocation"), cancellationToken);
            throw ServiceProblemException.Forbidden("second-supervisor", "another supervisor must approve this revocation");
        }

        if (authorisation.Status is AuthorisationStatus.Revoked or AuthorisationStatus.Expired)
        {
            ClearRevocation(authorisation);
            throw ServiceProblemException.Conflict("final", "the authorisation already ended");
        }

        var reasonCode = authorisation.RevocationReasonCode ?? string.Empty;
        var note = authorisation.RevocationNote;
        var handling = (await settings.GetAsync(cancellationToken)).Body.CaseHandling ?? new CaseHandlingSettings();
        var label = handling.StatusReasonList.FirstOrDefault(r => r.Code == reasonCode)?.Label;
        await audit.AppendAsync(session, new AuditEntry(actor, "authorisation.revocation-approved", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"requested by {requester}; {Describe(reasonCode, note)}", Purpose: Core.Services.Messaging.MessagePurposes.AuthorisationMaintenance), cancellationToken);
        ClearRevocation(authorisation);
        await ApplyAsync(authorisation, AuthorisationStatus.Revoked, reasonCode, label, note, null, actor, cancellationToken);
    }

    /// <summary>The requester withdraws, or another supervisor declines, the pending revocation; nothing else changes.</summary>
    public async Task CancelRevocationAsync(Guid authorisationId, string actor, string? note, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var authorisation = await session.GetAsync<Authorisation>(authorisationId, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("authorisation");
        if (authorisation.RevocationRequestedBy is not { } requester)
        {
            throw ServiceProblemException.Conflict("no-revocation", "no revocation is waiting for approval");
        }

        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, MaxNote)];
        var what = string.Equals(requester, actor, StringComparison.Ordinal) ? "withdrawn by the requester" : "declined by a second supervisor";
        ClearRevocation(authorisation);
        await audit.AppendAsync(session, new AuditEntry(actor, "authorisation.revocation-cancelled", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: text is null ? what : $"{what}: {text}", Purpose: Core.Services.Messaging.MessagePurposes.AuthorisationMaintenance), cancellationToken);
    }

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
        if (status == AuthorisationStatus.Revoked)
        {
            ClearRevocation(authorisation);
        }

        await ApplyAsync(authorisation, status, NationalSystem, NationalSystemLabel, note, null, SvcNationalAuthorisation.Actor, cancellationToken);
        return true;
    }

    private async Task ApplyAsync(Authorisation authorisation, AuthorisationStatus status, string reasonCode, LocalText? label, string? note, DateTimeOffset? suspendedUntil, string actor, CancellationToken cancellationToken)
    {
        authorisation.StatusReasonCode = reasonCode;
        authorisation.StatusNote = note;
        authorisation.SuspendedUntil = status == AuthorisationStatus.Suspended ? suspendedUntil : null;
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
                ? $"The destination suspended your authorisation until {until.AddDays(-1):yyyy-MM-dd}"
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
            WalletTxCode: offer?.TxCode), cancellationToken);
    }

    private async Task SetStatusAsync(Authorisation authorisation, AuthorisationStatus status, string actor, string reason, CancellationToken cancellationToken)
    {
        authorisation.Status = status;
        var session = unitOfWork.Session;
        await session.SaveAsync(AuthorisationStatusEvent.Create(Guid.CreateVersion7(), authorisation.Id, status, actor, reason, timeProvider.GetUtcNow()), cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "authorisation.status-changed", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"{status}: {reason}"), cancellationToken);
        await border.MarkChangedAsync(authorisation, authorisation.ApplicationId.ToString(), cancellationToken);
    }

    private static void ClearRevocation(Authorisation authorisation)
    {
        authorisation.RevocationRequestedBy = null;
        authorisation.RevocationRequestedAt = null;
        authorisation.RevocationReasonCode = null;
        authorisation.RevocationNote = null;
    }

    private static string Describe(string reasonCode, string? note) => note is null ? reasonCode : $"{reasonCode}: {note}";

    private static AuthorisationView ToView(Authorisation a, string applicationNumber) =>
        new(a.Id, a.AuthorisationNumber, a.ApplicationId, applicationNumber, a.ProductCode, a.Status, a.ValidFrom, a.ValidUntil, a.IssuedAt, BorderSyncView.Of(a), a.FastTrack, a.DocumentType, a.VisaEffect, NationalSyncView.Of(a), a.PartiallyVerified,
            StatusReasonCode: a.StatusReasonCode, StatusNote: a.StatusNote, SuspendedUntil: a.SuspendedUntil);
}
