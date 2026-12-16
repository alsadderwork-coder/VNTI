using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Integration;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Trips;

/// <summary>What the traveller declares (ADR-041 decision 1). The booking reference stays in this service.</summary>
public sealed record TripInput(Guid DraftId, string Mode, string? Carrier, string? ServiceNumber, DateOnly ArrivalDate, string? BookingReference);

public sealed record TripView(Guid Id, Guid DraftId, string Destination, string? ApplicationNumber, string Mode, string? Carrier, string? ServiceNumber, DateOnly ArrivalDate, string? BookingReference, string Status, IReadOnlyList<string> Reasons, DateTimeOffset? CheckedAt, DateTimeOffset CreatedAt);

/// <summary>
/// Trips the traveller declares in the app or portal, and the home service's side of the pre-travel check (ADR-041):
/// it sends the trip to the destination that granted the authorisation, keeps the answer, and answers the destination's
/// consultIssuer request about the record it issued (profile, travel document, identity evidence, card). The answer
/// carries a result and reason codes only.
/// </summary>
public sealed class SvcTrips(UnitOfWork vault, SvcAudit vaultAudit, SvcProfile profiles, TimeProvider timeProvider, HomeProgrammeOptions programme)
{
    public const int MaxUpcoming = 20;
    public const int MaxDaysAhead = 365;

    public async Task<IReadOnlyList<TripView>> ListAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var session = vault.Session;
        var trips = await session.Query<TravellerTrip>().Where(t => t.TravellerId == traveller.Id && t.Status != TripStatus.Cancelled).OrderBy(t => t.ArrivalDate).Take(100).ToListAsync(cancellationToken);
        var draftIds = trips.Select(t => t.DraftId).Distinct().ToList();
        var numbers = await session.Query<DestinationDraft>().Where(d => draftIds.Contains(d.Id)).Select(d => new { d.Id, d.ApplicationNumber }).ToListAsync(cancellationToken);
        return trips.Select(t => View(t, numbers.FirstOrDefault(n => n.Id == t.DraftId)?.ApplicationNumber)).ToList();
    }

    public async Task<TripView> DeclareAsync(Guid accountId, TripInput input, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var draft = await session.GetAsync<DestinationDraft>(input.DraftId, cancellationToken);
        if (draft is null || draft.TravellerId != traveller.Id)
        {
            throw ServiceProblemException.NotFound("application");
        }

        if (draft.Status != DraftStatus.Granted)
        {
            throw ServiceProblemException.Conflict("not-granted", "a trip can be added only under a granted authorisation");
        }

        var mode = (input.Mode ?? string.Empty).Trim().ToLowerInvariant();
        if (!WorkflowFacts.TripModes.Contains(mode))
        {
            throw ServiceProblemException.Invalid("mode", $"mode is one of {string.Join(", ", WorkflowFacts.TripModes)}");
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        if (input.ArrivalDate < today || input.ArrivalDate > today.AddDays(MaxDaysAhead))
        {
            throw ServiceProblemException.Invalid("arrivalDate", $"the arrival date is between today and {MaxDaysAhead} days ahead");
        }

        var carrier = Clean(input.Carrier, 40, "carrier");
        var service = Clean(input.ServiceNumber, 12, "serviceNumber");
        var booking = Clean(input.BookingReference, 12, "bookingReference");
        if (await session.Query<TravellerTrip>().CountAsync(t => t.TravellerId == traveller.Id && t.Status != TripStatus.Cancelled && t.ArrivalDate >= today, cancellationToken) >= MaxUpcoming)
        {
            throw ServiceProblemException.Conflict("too-many-trips", $"at most {MaxUpcoming} upcoming trips");
        }

        var now = timeProvider.GetUtcNow();
        var trip = TravellerTrip.Create(Guid.CreateVersion7(), traveller.Id, draft.Id, draft.Destination, mode, carrier, service, input.ArrivalDate, booking, now);
        await session.SaveAsync(trip, cancellationToken);

        // The booking reference is not sent: the destination receives booking data from carriers, not from VNTI.
        await session.EnqueueAsync(Deployments.Node(draft.Destination), MessageTypes.TripDeclared, MessagePurposes.PreTravelCheck, draft.Id.ToString(),
            new TripDeclaredV1(draft.Id, trip.Id, mode, carrier, service, input.ArrivalDate), now, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(traveller.AccountId.ToString(), "trip.declared", AuditOutcomes.Succeeded, TargetType: nameof(TravellerTrip), TargetId: trip.Id.ToString(), Purpose: MessagePurposes.PreTravelCheck, CorrelationId: draft.Id.ToString()), cancellationToken);
        return View(trip, draft.ApplicationNumber);
    }

    public async Task CancelAsync(Guid accountId, Guid tripId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var trip = await vault.Session.GetAsync<TravellerTrip>(tripId, cancellationToken);
        if (trip is null || trip.TravellerId != traveller.Id)
        {
            throw ServiceProblemException.NotFound("trip");
        }

        trip.Status = TripStatus.Cancelled;
        trip.UpdatedAt = timeProvider.GetUtcNow();
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(traveller.AccountId.ToString(), "trip.cancelled", AuditOutcomes.Succeeded, TargetType: nameof(TravellerTrip), TargetId: trip.Id.ToString(), Purpose: MessagePurposes.PreTravelCheck), cancellationToken);
    }

    /// <summary>
    /// O15: reminds the traveller once, a set number of days before arrival, with the destination's current answer for the
    /// trip. Nothing is sent to the destination; a trip still being checked says so. Returns the number sent.
    /// </summary>
    public async Task<int> SendArrivalRemindersAsync(CancellationToken cancellationToken)
    {
        if (programme.TripReminderDays <= 0)
        {
            return 0;
        }

        var session = vault.Session;
        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var horizon = today.AddDays(programme.TripReminderDays);
        var due = await session.Query<TravellerTrip>()
            .Where(t => t.ReminderSentAt == null && t.Status != TripStatus.Cancelled && t.ArrivalDate >= today && t.ArrivalDate <= horizon)
            .OrderBy(t => t.ArrivalDate)
            .Take(200)
            .ToListAsync(cancellationToken);
        foreach (var trip in due)
        {
            var traveller = await session.GetAsync<Traveller>(trip.TravellerId, cancellationToken);
            trip.ReminderSentAt = now;
            var (subject, body) = ReminderText(trip, traveller.PreferredLanguage == "ar");
            await session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.NotifyTraveller, MessagePurposes.TravellerNotification, $"{trip.Id}:reminder", new NotifyTravellerV1(traveller.AccountId, subject, body), now, cancellationToken);
        }

        return due.Count;
    }

    internal static (string Subject, string Body) ReminderText(TravellerTrip trip, bool arabic)
    {
        var date = trip.ArrivalDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return (trip.Status, arabic) switch
        {
            (TripStatus.Clear, false) => ($"Your trip to {trip.Destination} on {date}", "Your authorisation is valid for this trip. This is not a guarantee of entry; the border officer decides on arrival."),
            (TripStatus.Clear, true) => ($"رحلتك إلى {trip.Destination} في {date}", "تصريحك ساري لهذه الرحلة. هذا ليس ضماناً للدخول؛ يقرر ضابط الحدود عند الوصول."),
            (TripStatus.ActionNeeded, false) => ($"Action still needed before your trip to {trip.Destination}", $"Your trip on {date} needs your attention. Open My trips to see what."),
            (TripStatus.ActionNeeded, true) => ($"ما زال إجراء مطلوباً قبل رحلتك إلى {trip.Destination}", $"رحلتك في {date} تحتاج إلى إجراء. افتح «رحلاتي» لمعرفة السبب."),
            (_, false) => ($"Your trip to {trip.Destination} on {date}", $"{trip.Destination} has not answered yet. Check My trips before you travel."),
            (_, true) => ($"رحلتك إلى {trip.Destination} في {date}", $"لم ترد {trip.Destination} بعد. راجع «رحلاتي» قبل السفر."),
        };
    }

    /// <summary>The destination's answer. Only the destination the trip was sent to may give it; a removed trip ignores it.</summary>
    public async Task ApplyResultAsync(string sender, TripCheckResultV1 result, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var trip = await session.GetAsync<TravellerTrip>(result.TripId, LockMode.Upgrade, cancellationToken);
        if (trip is null || trip.DraftId != result.DraftId || Deployments.Node(trip.Destination) != sender)
        {
            throw new InvalidOperationException($"{sender} may not answer trip {result.TripId}.");
        }

        if (trip.Status == TripStatus.Cancelled)
        {
            return;
        }

        trip.Status = result.Result == TripChecks.Clear ? TripStatus.Clear : TripStatus.ActionNeeded;
        trip.Reasons = result.Reasons.Count == 0 ? null : string.Join(',', result.Reasons.Take(20));
        trip.CheckedAt = result.CheckedAt;
        trip.UpdatedAt = timeProvider.GetUtcNow();

        var traveller = await session.GetAsync<Traveller>(trip.TravellerId, cancellationToken);
        var arabic = traveller.PreferredLanguage == "ar";
        var (subject, body) = trip.Status == TripStatus.Clear
            ? arabic
                ? ($"رحلتك إلى {trip.Destination}", $"تصريحك ساري لرحلتك في {trip.ArrivalDate:yyyy-MM-dd}. هذا ليس ضماناً للدخول؛ يقرر ضابط الحدود عند الوصول.")
                : ($"Your trip to {trip.Destination}", $"Your authorisation is valid for your trip on {trip.ArrivalDate:yyyy-MM-dd}. This is not a guarantee of entry; the border officer decides on arrival.")
            : arabic
                ? ($"إجراء مطلوب قبل رحلتك إلى {trip.Destination}", "يلزم إجراء قبل رحلتك. افتح «رحلاتي» لمعرفة السبب.")
                : ($"Action needed before your trip to {trip.Destination}", "Something needs your attention before this trip. Open My trips to see what.");
        await session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.NotifyTraveller, MessagePurposes.TravellerNotification, trip.Id.ToString(), new NotifyTravellerV1(traveller.AccountId, subject, body), timeProvider.GetUtcNow(), cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(sender, "trip.answered", AuditOutcomes.Succeeded, TargetType: nameof(TravellerTrip), TargetId: trip.Id.ToString(), Reason: result.Result, Purpose: MessagePurposes.PreTravelCheck, CorrelationId: trip.DraftId.ToString()), cancellationToken);
    }

    /// <summary>
    /// ADR-041 decision 4: re-confirms the record this service issued for the application, for a trip on the given
    /// date. failed: the profile is suspended, or the document was replaced, cancelled or expires before arrival.
    /// review: the profile is in any other state than active, the identity evidence lapses before arrival, or the card
    /// was cancelled. Only a result and reason codes go back.
    /// </summary>
    public async Task AnswerConsultationAsync(string sender, IssuerConsultationRequestV1 request, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var draft = await session.GetAsync<DestinationDraft>(request.DraftId, cancellationToken);
        if (draft is null || Deployments.Node(draft.Destination) != sender)
        {
            throw new InvalidOperationException($"{sender} may not consult the record of draft {request.DraftId}.");
        }

        var (result, reasons) = await AssessAsync(draft, request.ArrivalDate, cancellationToken);
        var now = timeProvider.GetUtcNow();
        await session.EnqueueAsync(sender, MessageTypes.IssuerConsultationResult, MessagePurposes.PreTravelCheck, draft.Id.ToString(),
            new IssuerConsultationResultV1(draft.Id, request.ConsultationId, result, reasons, now), now, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(sender, "trip.issuer-answered", AuditOutcomes.Succeeded, TargetType: nameof(Traveller), TargetId: draft.TravellerId.ToString(),
            Reason: reasons.Count == 0 ? result : $"{result}: {string.Join(',', reasons)}", Purpose: MessagePurposes.PreTravelCheck, CorrelationId: request.ConsultationId.ToString()), cancellationToken);
    }

    public async Task<(string Result, IReadOnlyList<string> Reasons)> AssessAsync(DestinationDraft draft, DateOnly arrival, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var failed = new List<string>();
        var review = new List<string>();
        var traveller = await session.GetAsync<Traveller>(draft.TravellerId, cancellationToken);
        if (traveller.Status == ProfileStatus.Suspended)
        {
            failed.Add(TripChecks.ProfileNotActive);
        }
        else if (traveller.Status != ProfileStatus.Active)
        {
            review.Add(TripChecks.ProfileNotActive);
        }

        var document = await session.GetAsync<TravelDocument>(draft.DocumentId, cancellationToken);
        if (document is null || document.Status is DocumentStatus.Superseded or DocumentStatus.Cancelled)
        {
            failed.Add(TripChecks.DocumentReplaced);
        }
        else if (document.Status == DocumentStatus.Expired || document.ExpiresOn < arrival)
        {
            failed.Add(TripChecks.DocumentExpired);
        }

        var arrivalStart = new DateTimeOffset(arrival.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var evidence = await session.Query<EvidenceRecord>()
            .Where(e => e.TravellerId == draft.TravellerId && e.Kind == EvidenceKind.FaceMatch && e.Outcome == EvidenceOutcome.Passed)
            .OrderByDescending(e => e.ObservedAt).FirstOrDefaultAsync(cancellationToken);
        if (evidence is null || evidence.ValidUntil < arrivalStart)
        {
            review.Add(TripChecks.IdentityEvidenceExpired);
        }

        var cards = await session.Query<TravellerCard>().Where(c => c.TravellerId == draft.TravellerId && c.DocumentId == draft.DocumentId).Select(c => c.Status).ToListAsync(cancellationToken);
        if (cards.Count > 0 && !cards.Contains(TravellerCardStatus.Active) && cards.Contains(TravellerCardStatus.Cancelled))
        {
            review.Add(TripChecks.CardCancelled);
        }

        return failed.Count > 0
            ? (ActivityResults.Failed, [.. failed, .. review])
            : review.Count > 0 ? (ActivityResults.Review, review) : (ActivityResults.Passed, []);
    }

    private static string? Clean(string? value, int max, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim().ToUpperInvariant();
        if (trimmed.Length > max || trimmed.Any(c => !(char.IsLetterOrDigit(c) || c is ' ' or '-' or '.' or '&' or '\'')))
        {
            throw ServiceProblemException.Invalid(field, $"{field} is at most {max} letters, digits, spaces or dashes");
        }

        return trimmed;
    }

    private static TripView View(TravellerTrip t, string? applicationNumber) => new(t.Id, t.DraftId, t.Destination, applicationNumber, t.Mode, t.Carrier, t.ServiceNumber, t.ArrivalDate, t.BookingReference,
        t.Status switch { TripStatus.Clear => TripChecks.Clear, TripStatus.ActionNeeded => TripChecks.ActionNeeded, TripStatus.Cancelled => "cancelled", _ => "checking" },
        string.IsNullOrEmpty(t.Reasons) ? [] : t.Reasons.Split(','), t.CheckedAt, t.CreatedAt);
}
