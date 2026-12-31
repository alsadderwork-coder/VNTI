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

/// <summary>
/// What the traveller declares when they ask for trip clearance (ADR-041 decision 1, ADR-063 walkthrough item 14). The
/// booking reference stays in this service. <paramref name="FaceToken"/> is a new capture for the identity re-check;
/// ADR-075: with a real capture, <paramref name="PortraitDg2"/> is the passport chip's DG2 (base64), compared and not stored.
/// ADR-087: <paramref name="EntryType"/> is the entry right to buy, needed only when the nationality needs one and none is held.
/// ADR-093: <paramref name="PassportConfirmed"/> is the box "I will travel with this passport"; without it no trip is taken.
/// </summary>
public sealed record TripInput(Guid DraftId, string Mode, string? Carrier, string? ServiceNumber, DateOnly ArrivalDate, string? BookingReference,
    DateOnly? DepartureDate = null, string? Purpose = null, int? StayDays = null, string? FaceToken = null, string? PortraitDg2 = null, string? EntryType = null, bool PassportConfirmed = false);

public sealed record TripView(Guid Id, Guid DraftId, string Destination, string? ApplicationNumber, string Mode, string? Carrier, string? ServiceNumber, DateOnly ArrivalDate, string? BookingReference, string Status, IReadOnlyList<string> Reasons, DateTimeOffset? CheckedAt, DateTimeOffset CreatedAt,
    DateOnly? DepartureDate = null, string? Purpose = null, int? StayDays = null, bool IdentityRechecked = false, TravellerEntryRightView? EntryRight = null);

/// <summary>What the trip clearance form offers for one granted authorisation: the destination's window, purposes and longest stay.</summary>
/// ADR-074: with the entry types the destination offers the traveller's nationality (none when it needs none), the entry
/// rights already asked for, and whether a usable one is held.
public sealed record TripClearanceOption(Guid DraftId, string Destination, string? ApplicationNumber, int WindowHours, int MaxStayDays, IReadOnlyList<LookupOption> Purposes,
    IReadOnlyList<EntryTypeOffer>? EntryTypes = null, IReadOnlyList<TravellerEntryRightView>? EntryRights = null, bool EntryRightReady = true, TripPassportView? Passport = null);

/// <summary>ADR-093: the passport the approval is linked to, shown on the trip form filled in and locked.</summary>
/// <param name="Replaced">The profile holds a newer passport: the approval must be linked to it first.</param>
public sealed record TripPassportView(string Number, string FullName, string IssuingCountry, DateOnly ExpiresOn, bool Replaced);

/// <summary>
/// Trips the traveller declares in the app or portal, and the home service's side of the pre-travel check (ADR-041):
/// it sends the trip to the destination that granted the authorisation, keeps the answer, and answers the destination's
/// consultIssuer request about the record it issued (profile, travel document, identity evidence, card). The answer
/// carries a result and reason codes only. ADR-063 (walkthrough item 14): a trip is "Get clearance", the second level after
/// the pre-clearance. It opens a set number of hours before departure (each destination's setting), re-checks the
/// traveller's identity with a new capture, and asks the trip details the pre-clearance no longer asks: dates, flight,
/// purpose (the destination's list) and length of stay. ADR-087: the identity check comes before any payment. When the
/// nationality needs an entry right and none is held, the trip is kept with its passed check, the right is asked for, and
/// the trip goes to the destination by itself once the right is issued.
/// </summary>
public sealed class SvcTrips(UnitOfWork vault, SvcAudit vaultAudit, SvcProfile profiles, SvcCatalogue catalogue, TimeProvider timeProvider, HomeProgrammeOptions programme, SvcTravellerEntryRights entryRights, SvcFacePhotos photos)
{
    public const int MaxUpcoming = 20;
    public const int MaxDaysAhead = 365;
    public const string PurposeLookup = "purpose";

    /// <summary>The arrival may be at most this many days after the departure (long routes, connections).</summary>
    public const int MaxDaysInTransit = 3;

    /// <summary>Hours the calendar of the easternmost and the westernmost places is ahead of and behind UTC.</summary>
    private const int FurthestAhead = 14;
    private const int FurthestBehind = 12;

    /// <summary>The earliest day that is still "today" somewhere: a departure is over only when its day is over everywhere.</summary>
    private static DateOnly EarliestToday(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime.AddHours(-FurthestBehind));

    /// <summary>The newest trips first, the cancelled ones too: the traveller reads them under "Past" (ADR-098).</summary>
    public async Task<IReadOnlyList<TripView>> ListAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var session = vault.Session;
        var trips = await session.Query<TravellerTrip>().Where(t => t.TravellerId == traveller.Id).OrderByDescending(t => t.ArrivalDate).Take(100).ToListAsync(cancellationToken);
        var draftIds = trips.Select(t => t.DraftId).Distinct().ToList();
        var numbers = await session.Query<DestinationDraft>().Where(d => draftIds.Contains(d.Id)).Select(d => new { d.Id, d.ApplicationNumber }).ToListAsync(cancellationToken);
        var rights = await entryRights.ByIdsAsync(trips.Select(t => t.EntryRightId).OfType<Guid>().Distinct().ToList(), cancellationToken);
        return trips.Select(t => View(t, numbers.FirstOrDefault(n => n.Id == t.DraftId)?.ApplicationNumber, rights.FirstOrDefault(r => r.Id == t.EntryRightId))).ToList();
    }

    /// <summary>The granted authorisations the traveller can ask trip clearance under, with each destination's form choices.</summary>
    public async Task<IReadOnlyList<TripClearanceOption>> OptionsAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var drafts = await vault.Session.Query<DestinationDraft>().Where(d => d.TravellerId == traveller.Id && d.Status == DraftStatus.Granted && d.Role != DraftRole.HomeApproval).ToListAsync(cancellationToken);
        var options = new List<TripClearanceOption>();
        foreach (var draft in drafts)
        {
            var (window, maxStay, purposes) = await FormChoicesAsync(draft, cancellationToken);
            var offers = await entryRights.OffersAsync(draft, traveller.Nationality, cancellationToken);
            var ready = offers.Count == 0 || await entryRights.SatisfiedAsync(draft, traveller.Nationality, cancellationToken);
            options.Add(new TripClearanceOption(draft.Id, draft.Destination, draft.ApplicationNumber, window, maxStay, purposes, offers, await entryRights.ForDraftAsync(draft.Id, cancellationToken), ready, await PassportAsync(traveller, draft, cancellationToken)));
        }

        return options;
    }

    private async Task<TripPassportView?> PassportAsync(Traveller traveller, DestinationDraft draft, CancellationToken cancellationToken)
    {
        if (await vault.Session.GetAsync<TravelDocument>(draft.DocumentId, cancellationToken) is not { } document)
        {
            return null;
        }

        var personal = profiles.ReadPersonal(traveller)!;
        return new TripPassportView(profiles.DecryptNumber(document), $"{personal.GivenNames} {personal.Surname}".Trim(), document.IssuingCountry, document.ExpiresOn, document.Status is DocumentStatus.Superseded or DocumentStatus.Cancelled);
    }

    private async Task<(int WindowHours, int MaxStayDays, IReadOnlyList<LookupOption> Purposes)> FormChoicesAsync(DestinationDraft draft, CancellationToken cancellationToken)
    {
        var profile = await catalogue.ProfileAsync(draft.Destination, cancellationToken);
        var publication = (await catalogue.FindCurrentAsync(draft.Destination, draft.ProductCode, cancellationToken))?.Publication
            ?? await catalogue.PublicationAsync(draft.Destination, draft.ProductCode, draft.ProductVersion, cancellationToken);
        var purposes = publication?.Lookups?.GetValueOrDefault(PurposeLookup) ?? [];
        return (Math.Clamp(profile?.ClearanceWindowHours ?? Settings.ApplicationPreferences.DefaultClearanceWindowHours, 1, 168), publication?.MaxStayDays ?? 0, purposes);
    }

    /// <summary>The window as the traveller reads it: whole days in days, anything else in hours.</summary>
    public static string WindowText(int hours) => hours % 24 != 0 ? $"{hours} hours" : hours == 24 ? "24 hours" : $"{hours / 24} days";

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

        // ADR-074, ADR-087: a nationality the destination asks an entry right of needs an issued one, valid, with entries
        // left. Without it the trip waits for the type chosen here; the right is asked for only after the identity check.
        var needsRight = !await entryRights.SatisfiedAsync(draft, traveller.Nationality, cancellationToken);
        if (needsRight)
        {
            if (string.IsNullOrWhiteSpace(input.EntryType))
            {
                throw ServiceProblemException.Conflict("entry-right-required", $"{draft.Destination} needs an entry right for your nationality; choose an entry type");
            }

            await entryRights.RequireOfferedAsync(draft, traveller.Nationality, input.EntryType, cancellationToken);
            if (await session.Query<TravellerTrip>().AnyAsync(t => t.DraftId == draft.Id && t.Status == TripStatus.WaitingEntryRight, cancellationToken))
            {
                throw ServiceProblemException.Conflict("trip-waiting", $"another trip to {draft.Destination} already waits for its entry right; pay for it or remove that trip first");
            }
        }

        var mode = (input.Mode ?? string.Empty).Trim().ToLowerInvariant();
        if (!WorkflowFacts.TripModes.Contains(mode))
        {
            throw ServiceProblemException.Invalid("mode", $"mode is one of {string.Join(", ", WorkflowFacts.TripModes)}");
        }

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        // The days are those of the traveller's own calendar, which may be a day before or after this one (ADR-097).
        var earliest = EarliestToday(now);
        // ADR-063: clearance opens the destination's window before departure, never earlier, and never after the day of departure.
        var (window, _, purposes) = await FormChoicesAsync(draft, cancellationToken);
        if (input.DepartureDate is not { } departure)
        {
            throw ServiceProblemException.Invalid("departureDate", "the departure date is required");
        }

        if (departure < earliest)
        {
            throw ServiceProblemException.Invalid("departureDate", "the departure is in the past");
        }

        if (input.ArrivalDate < earliest || input.ArrivalDate > today.AddDays(MaxDaysAhead))
        {
            throw ServiceProblemException.Invalid("arrivalDate", $"the arrival date is between today and {MaxDaysAhead} days ahead");
        }

        if (departure > DateOnly.FromDateTime(now.UtcDateTime.AddHours(window + FurthestAhead)))
        {
            throw ServiceProblemException.Invalid("departureDate", $"the departure must be within {WindowText(window)} from now for {draft.Destination}; add this trip from {departure.AddDays(-window / 24):yyyy-MM-dd}");
        }

        if (input.ArrivalDate < departure.AddDays(-1) || input.ArrivalDate > departure.AddDays(MaxDaysInTransit))
        {
            throw ServiceProblemException.Invalid("arrivalDate", $"the arrival date is within {MaxDaysInTransit} days of the departure");
        }

        // ADR-093: the trip is asked for with the passport of the approval, and the traveller says so.
        var passport = await PassportAsync(traveller, draft, cancellationToken);
        if (passport is null or { Replaced: true })
        {
            throw ServiceProblemException.Conflict("passport-changed", $"your passport changed since {draft.Destination} approved you; the approval must be linked to the new passport first");
        }

        if (passport.ExpiresOn < input.ArrivalDate)
        {
            throw ServiceProblemException.Invalid("passport-expires", $"this passport expires on {passport.ExpiresOn:yyyy-MM-dd}, before you arrive; renew it and update your profile first");
        }

        if (!input.PassportConfirmed)
        {
            throw ServiceProblemException.Invalid("passportConfirmed", "confirm that you will travel with this passport");
        }

        var purpose = (input.Purpose ?? string.Empty).Trim();
        if (purposes.Count > 0 ? !purposes.Any(p => p.Code == purpose) : purpose.Length is 0 or > 40)
        {
            throw ServiceProblemException.Invalid("purpose", "choose the purpose of travel from the list");
        }

        if (input.StayDays is not ({ } stay and >= 1 and <= 365))
        {
            throw ServiceProblemException.Invalid("stayDays", "the length of stay is 1 to 365 days");
        }

        var carrier = Clean(input.Carrier, 40, "carrier");
        var service = Clean(input.ServiceNumber, 12, "serviceNumber");
        var booking = Clean(input.BookingReference, 12, "bookingReference");
        if (await session.Query<TravellerTrip>().CountAsync(t => t.TravellerId == traveller.Id && t.Status != TripStatus.Cancelled && t.ArrivalDate >= today, cancellationToken) >= MaxUpcoming)
        {
            throw ServiceProblemException.Conflict("too-many-trips", $"at most {MaxUpcoming} upcoming trips");
        }

        // ADR-063: a new capture proves the traveller still holds the verified passport. A failed re-check sends nothing.
        var recheck = await profiles.RecheckIdentityAsync(traveller, input.FaceToken ?? string.Empty, cancellationToken, input.PortraitDg2);
        if (!recheck.Passed)
        {
            throw ServiceProblemException.Invalid("faceToken", "the identity check did not pass; take a new selfie and try again");
        }

        var trip = TravellerTrip.Create(Guid.CreateVersion7(), traveller.Id, draft.Id, draft.Destination, mode, carrier, service, input.ArrivalDate, booking, now);
        trip.DepartureDate = departure;
        trip.Purpose = purpose;
        trip.StayDays = stay;
        trip.IdentityRechecked = true;
        trip.PassportConfirmedAt = now;
        TravellerEntryRight? right = null;
        if (needsRight)
        {
            right = await entryRights.RequestForTripAsync(traveller, draft, input.EntryType!, cancellationToken);
            trip.Status = TripStatus.WaitingEntryRight;
            trip.EntryRightId = right.Id;
        }

        await session.SaveAsync(trip, cancellationToken);
        // ADR-076: the destination's officers see the selfie of this trip next to the photos of the application.
        var photo = await photos.KeepForTripAsync(traveller.Id, trip.Id, recheck.Live, cancellationToken);

        if (right is null)
        {
            await SendForClearanceAsync(trip, photo, now, cancellationToken);
        }

        await vaultAudit.AppendAsync(session, new AuditEntry(traveller.AccountId.ToString(), "trip.declared", AuditOutcomes.Succeeded, TargetType: nameof(TravellerTrip), TargetId: trip.Id.ToString(), Purpose: MessagePurposes.PreTravelCheck, CorrelationId: draft.Id.ToString()), cancellationToken);
        return View(trip, draft.ApplicationNumber, right is null ? null : SvcTravellerEntryRights.View(right));
    }

    /// <summary>
    /// The booking reference is not sent: the destination receives booking data from carriers, not from VNTI. The longest
    /// stay is judged by the destination (stay-too-long), not here.
    /// </summary>
    private Task SendForClearanceAsync(TravellerTrip trip, AttachmentV1? photo, DateTimeOffset now, CancellationToken cancellationToken) =>
        vault.Session.EnqueueAsync(Deployments.Node(trip.Destination), MessageTypes.TripDeclared, MessagePurposes.PreTravelCheck, trip.DraftId.ToString(),
            new TripDeclaredV1(trip.DraftId, trip.Id, trip.Mode, trip.Carrier, trip.ServiceNumber, trip.ArrivalDate, trip.DepartureDate, trip.Purpose, trip.StayDays, trip.IdentityRechecked, photo, trip.PassportConfirmedAt), now, cancellationToken);

    /// <summary>
    /// ADR-087: the destination reported the entry right a trip waits for. Issued: the trip goes for clearance with the
    /// selfie of its own check, unless its day of departure passed. Refused, or no longer usable: the trip ends with that reason.
    /// </summary>
    public async Task FollowEntryRightAsync(Guid entryRightId, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var right = await session.GetAsync<TravellerEntryRight>(entryRightId, cancellationToken);
        if (right is null || right.Status is EntryRightStatuses.Requested or EntryRightStatuses.PaymentRequired or EntryRightStatuses.Applying)
        {
            return;
        }

        var waiting = await session.Query<TravellerTrip>().Where(t => t.EntryRightId == entryRightId && t.Status == TripStatus.WaitingEntryRight).Select(t => t.Id).ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        foreach (var id in waiting)
        {
            var trip = await session.GetAsync<TravellerTrip>(id, LockMode.Upgrade, cancellationToken);
            if (trip.Status != TripStatus.WaitingEntryRight)
            {
                continue;
            }

            if (right.Status != EntryRightStatuses.Issued)
            {
                await EndWaitingAsync(trip, TripChecks.EntryRightRefused, now, cancellationToken);
            }
            else if (trip.DepartureDate < EarliestToday(now))
            {
                await EndWaitingAsync(trip, TripChecks.EntryRightLate, now, cancellationToken);
            }
            else
            {
                trip.Status = TripStatus.Checking;
                trip.UpdatedAt = now;
                await SendForClearanceAsync(trip, await photos.ForTripAsync(trip.TravellerId, trip.Id, cancellationToken), now, cancellationToken);
                await vaultAudit.AppendAsync(session, new AuditEntry("system", "trip.sent-after-entry-right", AuditOutcomes.Succeeded, TargetType: nameof(TravellerTrip), TargetId: trip.Id.ToString(), Purpose: MessagePurposes.PreTravelCheck, CorrelationId: trip.DraftId.ToString()), cancellationToken);
            }
        }
    }

    /// <summary>ADR-087: ends the trips whose day of departure passed while they waited for an entry right. Run by the home jobs worker; returns the number ended.</summary>
    public async Task<int> EndLateTripsAsync(CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var now = timeProvider.GetUtcNow();
        var earliest = EarliestToday(now);
        var late = await session.Query<TravellerTrip>().Where(t => t.Status == TripStatus.WaitingEntryRight && t.DepartureDate < earliest).OrderBy(t => t.DepartureDate).Select(t => t.Id).Take(200).ToListAsync(cancellationToken);
        var ended = 0;
        foreach (var id in late)
        {
            var trip = await session.GetAsync<TravellerTrip>(id, LockMode.Upgrade, cancellationToken);
            if (trip.Status == TripStatus.WaitingEntryRight)
            {
                await EndWaitingAsync(trip, TripChecks.EntryRightLate, now, cancellationToken);
                ended++;
            }
        }

        return ended;
    }

    private async Task EndWaitingAsync(TravellerTrip trip, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        trip.Status = TripStatus.ActionNeeded;
        trip.Reasons = reason;
        trip.UpdatedAt = now;
        var traveller = await session.GetAsync<Traveller>(trip.TravellerId, cancellationToken);
        var (subject, body) = (reason, traveller.PreferredLanguage == "ar") switch
        {
            (TripChecks.EntryRightLate, false) => ($"Your trip to {trip.Destination} was not sent for clearance", "Its departure passed before your entry right was issued. An entry right issued later stays usable for another trip."),
            (TripChecks.EntryRightLate, true) => ($"لم تُرسل رحلتك إلى {trip.Destination} للتصريح", "مرّ موعد المغادرة قبل صدور حق الدخول. حق الدخول الذي يصدر لاحقاً يبقى صالحاً لرحلة أخرى."),
            (_, false) => ($"Your trip to {trip.Destination} was not sent for clearance", "The country did not issue the entry right the trip needs. Open My trips to see why."),
            (_, true) => ($"لم تُرسل رحلتك إلى {trip.Destination} للتصريح", "لم تصدر الدولة حق الدخول الذي تحتاجه الرحلة. افتح «رحلاتي» لمعرفة السبب."),
        };
        await session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.NotifyTraveller, MessagePurposes.TravellerNotification, trip.Id.ToString(), new NotifyTravellerV1(traveller.AccountId, subject, body), now, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry("system", "trip.not-sent", AuditOutcomes.Succeeded, TargetType: nameof(TravellerTrip), TargetId: trip.Id.ToString(), Reason: reason, Purpose: MessagePurposes.PreTravelCheck, CorrelationId: trip.DraftId.ToString()), cancellationToken);
    }

    public async Task CancelAsync(Guid accountId, Guid tripId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var trip = await vault.Session.GetAsync<TravellerTrip>(tripId, cancellationToken);
        if (trip is null || trip.TravellerId != traveller.Id)
        {
            throw ServiceProblemException.NotFound("trip");
        }

        if (trip.Status == TripStatus.Cancelled)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        if (trip.ArrivalDate < EarliestToday(now))
        {
            throw ServiceProblemException.Conflict("trip-past", "a trip that is over stays in your list");
        }

        // ADR-098: a trip that still waited for its entry right was never sent; any other one is known to the destination.
        if (trip.Status != TripStatus.WaitingEntryRight && trip.Reasons is not (TripChecks.EntryRightLate or TripChecks.EntryRightRefused))
        {
            await vault.Session.EnqueueAsync(Deployments.Node(trip.Destination), MessageTypes.TripCancelled, MessagePurposes.PreTravelCheck, trip.DraftId.ToString(), new TripCancelledV1(trip.DraftId, trip.Id, now), now, cancellationToken);
        }

        trip.Status = TripStatus.Cancelled;
        trip.UpdatedAt = now;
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
            (TripStatus.WaitingEntryRight, false) => ($"Your trip to {trip.Destination} on {date} still waits", "The trip is not sent for clearance until its entry right is paid and issued. Open My trips."),
            (TripStatus.WaitingEntryRight, true) => ($"رحلتك إلى {trip.Destination} في {date} ما زالت تنتظر", "لا تُرسل الرحلة للتصريح قبل دفع حق الدخول وصدوره. افتح «رحلاتي»."),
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

        if (trip.Status is TripStatus.Cancelled or TripStatus.WaitingEntryRight)
        {
            return;
        }

        trip.Status = result.Result == TripChecks.Clear ? TripStatus.Clear : TripStatus.ActionNeeded;
        trip.Reasons = result.Reasons.Count == 0 ? null : string.Join(',', result.Reasons.Take(20));
        trip.CheckedAt = result.CheckedAt;
        trip.UpdatedAt = timeProvider.GetUtcNow();

        await vaultAudit.AppendAsync(session, new AuditEntry(sender, "trip.answered", AuditOutcomes.Succeeded, TargetType: nameof(TravellerTrip), TargetId: trip.Id.ToString(), Reason: result.Result, Purpose: MessagePurposes.PreTravelCheck, CorrelationId: trip.DraftId.ToString()), cancellationToken);
        if (result.Reasons.Count > 0 && result.Reasons.All(TripChecks.FollowsApproval))
        {
            // The message about the approval itself already says what happened to its trips.
            return;
        }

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

    private static TripView View(TravellerTrip t, string? applicationNumber, TravellerEntryRightView? right = null) => new(t.Id, t.DraftId, t.Destination, applicationNumber, t.Mode, t.Carrier, t.ServiceNumber, t.ArrivalDate, t.BookingReference,
        t.Status switch { TripStatus.Clear => TripChecks.Clear, TripStatus.ActionNeeded => TripChecks.ActionNeeded, TripStatus.WaitingEntryRight => TripChecks.WaitingEntryRight, TripStatus.Cancelled => "cancelled", _ => "checking" },
        string.IsNullOrEmpty(t.Reasons) ? [] : t.Reasons.Split(','), t.CheckedAt, t.CreatedAt, t.DepartureDate, t.Purpose, t.StayDays, t.IdentityRechecked, right);
}
