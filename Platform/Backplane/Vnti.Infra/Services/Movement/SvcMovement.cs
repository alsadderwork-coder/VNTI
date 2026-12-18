using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Movement;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Movement;

public sealed record BorderEventInput(
    string Source,
    string SourceEventId,
    string Direction,
    DateTimeOffset EventTime,
    string SourceTimeZone,
    string Checkpoint,
    string DocumentNumber,
    string IssuingCountry,
    string? IdentityVerificationRef,
    string? CorrectsSourceEventId = null,
    bool Reversal = false);

public sealed record AirlineEventInput(string Source, string SourceEventId, string Flight, AirlineEventType EventType, DateTimeOffset EventTime, string DocumentNumber, string IssuingCountry);

public sealed record BookingInput(string Source, string SourceRecordId, string BookingReference, string DocumentNumber, string IssuingCountry, DateOnly ExpectedArrival, DateOnly? ExpectedDeparture, string? InboundFlight);

public sealed record IngestResult(int Accepted, int Duplicates, int Linked);

public sealed record MovementEventView(string Source, string SourceEventId, MovementDirection Direction, DateTimeOffset EventTime, string SourceTimeZone, string Checkpoint, string DocumentReference, MovementState State, string? CorrectsSourceEventId, DateTimeOffset IngestedAt);

public sealed record DiscrepancyView(Guid Id, Guid AuthorisationId, string AuthorisationNumber, DiscrepancyKind Kind, string Detail, DiscrepancyStatus Status, DateTimeOffset DetectedAt, string? ReviewedBy, string? ReviewNote, DateTimeOffset? ReviewedAt);

public sealed record MovementHistoryView(
    Guid AuthorisationId,
    string AuthorisationNumber,
    int PermittedDaysPerStay,
    int ExtensionDays,
    StayRules Rules,
    IReadOnlyList<MovementEventView> BorderEvents,
    IReadOnlyList<Stay> Stays,
    IReadOnlyList<BookingInput> Bookings,
    IReadOnlyList<AirlineEventInput> AirlineEvents,
    IReadOnlyList<DiscrepancyView> Discrepancies);

/// <summary>Movement summary a source country may release about a subject (FR-MOV-013..015): no raw events.</summary>
public sealed record MovementComplianceSummary(
    string Jurisdiction,
    DateOnly? CoverageFrom,
    DateOnly CoverageTo,
    IReadOnlyList<string> Sources,
    bool ExitDataComplete,
    int Stays,
    int TotalDays,
    int OpenDiscrepancies,
    int EstablishedViolations,
    DateTimeOffset VerifiedAt,
    IReadOnlyList<string> Limitations);

/// <summary>
/// Movement ingestion, reconciliation and stay compliance in one National Node (FR-MOV). Feeds are
/// idempotent per (source, event id) and tolerate duplicates, delays, corrections, reversals and
/// out-of-order arrival. Only authoritative border events count; a discrepancy is for review and
/// only an officer can establish a violation.
/// </summary>
public sealed class SvcMovement(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, SvcBorderWriteBack border, NodeSettings node, TimeProvider timeProvider)
{
    public const string SignatureHeader = "X-Vnti-Signature";
    public const string Reconciler = "reconciliation";

    /// <summary>
    /// Feed signature: HMAC-SHA256 over "movement.timestamp.body" with the node's integration secret,
    /// five minute tolerance, constant-time compare. The "movement." prefix keeps it distinct from
    /// payment webhooks that share the pilot secret.
    /// </summary>
    public bool VerifySignature(string? header, string body)
    {
        if (string.IsNullOrEmpty(header))
        {
            return false;
        }

        var parts = header.Split(',').Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);
        if (!parts.TryGetValue("t", out var timestamp) || !parts.TryGetValue("v1", out var signature)
            || !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || (timeProvider.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(seconds)).Duration() > SvcPayments.Tolerance)
        {
            return false;
        }

        var expected = Sign(node.PaymentWebhookSecret, timestamp, body);
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature));
    }

    /// <summary>
    /// ADR-061 decision 5 (ADR-034 decision 5): the first recorded entry on an authorisation that was partially verified.
    /// The officer confirmed the person at the border, so the mark is cleared and the traveller's home service is told:
    /// it records "confirmed in person by this country on this date" and, for a first-time visitor, may upgrade the basis.
    /// </summary>
    private async Task FirstEntryAsync(Authorisation authorisation, DateTimeOffset enteredAt, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        authorisation.PartiallyVerified = false;
        var application = await session.GetAsync<DestinationApplication>(authorisation.ApplicationId, cancellationToken);
        await session.EnqueueAsync(application.HomeDeployment, MessageTypes.FirstEntryRecorded, MessagePurposes.StatusNotification, application.HomeDraftId.ToString(),
            new FirstEntryRecordedV1(application.HomeDraftId, node.CountryValue, enteredAt), timeProvider.GetUtcNow(), cancellationToken);
        await audit.AppendAsync(session, new AuditEntry("border-feed", "authorisation.confirmed-in-person", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), CorrelationId: application.HomeDraftId.ToString()), cancellationToken);
    }

    public static string Sign(string secret, string timestamp, string body) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"movement.{timestamp}.{body}")));

    public async Task<IngestResult> IngestBorderEventsAsync(IReadOnlyList<BorderEventInput> inputs, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        int accepted = 0, duplicates = 0, linked = 0;
        var touched = new HashSet<Guid>();
        foreach (var input in inputs)
        {
            Require(input.Source, "source");
            Require(input.SourceEventId, "sourceEventId");
            if (await session.Query<MovementEvent>().AnyAsync(e => e.Source == input.Source && e.SourceEventId == input.SourceEventId, cancellationToken))
            {
                duplicates++;
                continue;
            }

            MovementEvent? original = null;
            if (input.CorrectsSourceEventId is not null)
            {
                original = await session.Query<MovementEvent>().SingleOrDefaultAsync(e => e.Source == input.Source && e.SourceEventId == input.CorrectsSourceEventId, cancellationToken);
            }

            if (!Enum.TryParse<MovementDirection>(input.Direction, ignoreCase: true, out var direction))
            {
                if (!input.Reversal || original is null)
                {
                    throw ServiceProblemException.Invalid("direction", "Entry or Exit");
                }

                direction = original.Direction;
            }

            var lookup = caseStatus.Protector.Lookup(input.DocumentNumber.Trim().ToUpperInvariant());
            var issuing = input.IssuingCountry.Trim().ToUpperInvariant();
            var authorisation = await MatchAuthorisationAsync(lookup, issuing, input.EventTime, cancellationToken);
            var row = MovementEvent.Create(
                Guid.CreateVersion7(), input.Source, input.SourceEventId, direction, input.EventTime.ToUniversalTime(), input.SourceTimeZone, now,
                input.Checkpoint, node.CountryValue, Mask(input.DocumentNumber), lookup, issuing, input.IdentityVerificationRef, input.CorrectsSourceEventId);
            row.AuthorisationId = authorisation?.Id;

            // A reversal or a correction supersedes the original; the original keeps its data (FR-MOV-012).
            if (input.Reversal)
            {
                row.State = MovementState.Reversed;
            }

            if (original is not null)
            {
                original.State = input.Reversal ? MovementState.Reversed : MovementState.Corrected;
            }

            // Out of order: a correction or reversal for this event may already be here.
            var replacement = await session.Query<MovementEvent>().FirstOrDefaultAsync(e => e.Source == input.Source && e.CorrectsSourceEventId == input.SourceEventId, cancellationToken);
            if (replacement is not null)
            {
                row.State = replacement.State == MovementState.Reversed ? MovementState.Reversed : MovementState.Corrected;
            }

            await session.SaveAsync(row, cancellationToken);
            accepted++;
            if (authorisation is not null)
            {
                linked++;
                touched.Add(authorisation.Id);
                if (authorisation.PartiallyVerified && direction == MovementDirection.Entry && !input.Reversal && input.CorrectsSourceEventId is null)
                {
                    await FirstEntryAsync(authorisation, row.EventTime, cancellationToken);
                }
            }

            if (original?.AuthorisationId is { } originalAuthorisation)
            {
                touched.Add(originalAuthorisation);
            }
        }

        await audit.AppendAsync(session, new AuditEntry("border-feed", "movement.border-events-ingested", AuditOutcomes.Succeeded, node.CountryValue, Reason: $"{accepted} accepted, {duplicates} duplicates, {linked} linked"), cancellationToken);
        foreach (var id in touched)
        {
            await ReconcileAsync(id, cancellationToken);
        }

        return new IngestResult(accepted, duplicates, linked);
    }

    public async Task<IngestResult> IngestAirlineEventsAsync(IReadOnlyList<AirlineEventInput> inputs, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        int accepted = 0, duplicates = 0, linked = 0;
        foreach (var input in inputs)
        {
            if (await session.Query<AirlineEvent>().AnyAsync(e => e.Source == input.Source && e.SourceEventId == input.SourceEventId, cancellationToken))
            {
                duplicates++;
                continue;
            }

            var lookup = caseStatus.Protector.Lookup(input.DocumentNumber.Trim().ToUpperInvariant());
            var issuing = input.IssuingCountry.Trim().ToUpperInvariant();
            var row = AirlineEvent.Create(Guid.CreateVersion7(), input.Source, input.SourceEventId, input.Flight, input.EventType, input.EventTime.ToUniversalTime(), lookup, issuing, now);
            row.AuthorisationId = (await MatchAuthorisationAsync(lookup, issuing, input.EventTime, cancellationToken))?.Id;
            linked += row.AuthorisationId is null ? 0 : 1;
            await session.SaveAsync(row, cancellationToken);
            accepted++;
        }

        await audit.AppendAsync(session, new AuditEntry("carrier-feed", "movement.airline-events-ingested", AuditOutcomes.Succeeded, node.CountryValue, Reason: $"{accepted} accepted, {duplicates} duplicates, {linked} linked"), cancellationToken);
        return new IngestResult(accepted, duplicates, linked);
    }

    public async Task<IngestResult> IngestBookingsAsync(IReadOnlyList<BookingInput> inputs, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var now = timeProvider.GetUtcNow();
        int accepted = 0, duplicates = 0, linked = 0;
        foreach (var input in inputs)
        {
            if (await session.Query<PassengerBooking>().AnyAsync(b => b.Source == input.Source && b.SourceRecordId == input.SourceRecordId, cancellationToken))
            {
                duplicates++;
                continue;
            }

            var lookup = caseStatus.Protector.Lookup(input.DocumentNumber.Trim().ToUpperInvariant());
            var issuing = input.IssuingCountry.Trim().ToUpperInvariant();
            var row = PassengerBooking.Create(Guid.CreateVersion7(), input.Source, input.SourceRecordId, input.BookingReference, lookup, issuing, input.ExpectedArrival, input.ExpectedDeparture, input.InboundFlight, now);
            var arrival = new DateTimeOffset(input.ExpectedArrival.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            row.AuthorisationId = (await MatchAuthorisationAsync(lookup, issuing, arrival, cancellationToken))?.Id;
            linked += row.AuthorisationId is null ? 0 : 1;
            await session.SaveAsync(row, cancellationToken);
            accepted++;
        }

        await audit.AppendAsync(session, new AuditEntry("carrier-feed", "movement.bookings-ingested", AuditOutcomes.Succeeded, node.CountryValue, Reason: $"{accepted} accepted, {duplicates} duplicates, {linked} linked"), cancellationToken);
        return new IngestResult(accepted, duplicates, linked);
    }

    /// <summary>Authorisations with movement data, for the scheduled reconciliation pass.</summary>
    public async Task<IReadOnlyList<Guid>> DueReconciliationsAsync(CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var fromEvents = await session.Query<MovementEvent>().Where(e => e.AuthorisationId != null).Select(e => e.AuthorisationId!.Value).Distinct().ToListAsync(cancellationToken);
        var fromBookings = await session.Query<PassengerBooking>().Where(b => b.AuthorisationId != null).Select(b => b.AuthorisationId!.Value).Distinct().ToListAsync(cancellationToken);
        return fromEvents.Union(fromBookings).ToList();
    }

    public async Task<ComplianceResult> ReconcileAsync(Guid authorisationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var authorisation = await session.GetAsync<Authorisation>(authorisationId, cancellationToken) ?? throw ServiceProblemException.NotFound("authorisation");
        var (result, _, _) = await EvaluateAsync(authorisation, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var existing = await session.Query<MovementDiscrepancy>().Where(d => d.AuthorisationId == authorisationId).ToListAsync(cancellationToken);
        foreach (var candidate in result.Discrepancies)
        {
            var row = existing.FirstOrDefault(d => d.Kind == candidate.Kind && d.OccurrenceKey == candidate.OccurrenceKey);
            if (row is null)
            {
                await session.SaveAsync(MovementDiscrepancy.Create(Guid.CreateVersion7(), authorisationId, authorisation.SubjectId, candidate.Kind, candidate.OccurrenceKey, candidate.Detail, now), cancellationToken);
                await audit.AppendAsync(session, new AuditEntry(Reconciler, "movement.discrepancy-opened", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(Authorisation), TargetId: authorisationId.ToString(), Reason: $"{candidate.Kind}: {candidate.Detail}"), cancellationToken);
            }
            else if (row.Status == DiscrepancyStatus.Open)
            {
                row.Detail = candidate.Detail;
            }
        }

        // Later data (a delayed exit, a correction) can resolve an open discrepancy; reviewed ones stay as decided.
        foreach (var stale in existing.Where(d => d.Status == DiscrepancyStatus.Open && !result.Discrepancies.Any(c => c.Kind == d.Kind && c.OccurrenceKey == d.OccurrenceKey)))
        {
            stale.Status = DiscrepancyStatus.Dismissed;
            stale.ReviewedBy = Reconciler;
            stale.ReviewNote = "resolved by later movement data";
            stale.ReviewedAt = now;
        }

        return result;
    }

    public async Task<IReadOnlyList<DiscrepancyView>> DiscrepanciesAsync(DiscrepancyStatus? status, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var query = session.Query<MovementDiscrepancy>();
        if (status is { } s)
        {
            query = query.Where(d => d.Status == s);
        }

        var rows = await query.OrderByDescending(d => d.DetectedAt).Take(200).ToListAsync(cancellationToken);
        var ids = rows.Select(r => r.AuthorisationId).Distinct().ToList();
        var numbers = (await session.Query<Authorisation>().Where(a => ids.Contains(a.Id)).Select(a => new { a.Id, a.AuthorisationNumber }).ToListAsync(cancellationToken)).ToDictionary(a => a.Id, a => a.AuthorisationNumber);
        return rows.Select(r => ToView(r, numbers.GetValueOrDefault(r.AuthorisationId, string.Empty))).ToList();
    }

    /// <summary>FR-MOV-011: only a reviewing officer can establish a violation; the note is required either way.</summary>
    public async Task<DiscrepancyView> ReviewAsync(Guid id, bool establish, string note, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(note))
        {
            throw ServiceProblemException.Invalid("note", "record the basis of the review under the destination's rules");
        }

        var session = unitOfWork.Session;
        var row = await session.GetAsync<MovementDiscrepancy>(id, cancellationToken) ?? throw ServiceProblemException.NotFound("discrepancy");
        if (row.Status != DiscrepancyStatus.Open)
        {
            throw ServiceProblemException.Conflict("reviewed", "this discrepancy has already been reviewed");
        }

        if (establish && row.Kind == DiscrepancyKind.ExpectedEntryNotObserved)
        {
            throw ServiceProblemException.Invalid("establish", "a missing expected arrival is not a violation; dismiss it with a note");
        }

        row.Status = establish ? DiscrepancyStatus.Established : DiscrepancyStatus.Dismissed;
        row.ReviewedBy = actor;
        row.ReviewNote = note.Trim();
        row.ReviewedAt = timeProvider.GetUtcNow();
        await audit.AppendAsync(session, new AuditEntry(actor, establish ? "movement.violation-established" : "movement.discrepancy-dismissed", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(MovementDiscrepancy), TargetId: id.ToString(), Reason: row.ReviewNote), cancellationToken);
        var authorisation = await session.GetAsync<Authorisation>(row.AuthorisationId, cancellationToken);
        return ToView(row, authorisation?.AuthorisationNumber ?? string.Empty);
    }

    public async Task GrantExtensionAsync(Guid authorisationId, int days, string reason, string actor, CancellationToken cancellationToken)
    {
        if (days is < 1 or > 365 || string.IsNullOrWhiteSpace(reason))
        {
            throw ServiceProblemException.Invalid("extension", "1 to 365 days and a reason are required");
        }

        var session = unitOfWork.Session;
        var authorisation = await session.GetAsync<Authorisation>(authorisationId, cancellationToken) ?? throw ServiceProblemException.NotFound("authorisation");
        authorisation.StayExtensionDays += days;
        await border.MarkChangedAsync(authorisation, authorisation.ApplicationId.ToString(), cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "movement.stay-extended", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(Authorisation), TargetId: authorisationId.ToString(), Reason: $"+{days} days: {reason.Trim()}"), cancellationToken);
        await ReconcileAsync(authorisationId, cancellationToken);
    }

    public async Task<MovementHistoryView> HistoryAsync(string authorisationNumber, string actor, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var authorisation = await session.Query<Authorisation>().SingleOrDefaultAsync(a => a.AuthorisationNumber == authorisationNumber, cancellationToken)
            ?? throw ServiceProblemException.NotFound("authorisation");
        var (result, rules, events) = await EvaluateAsync(authorisation, cancellationToken);
        var bookings = await session.Query<PassengerBooking>().Where(b => b.AuthorisationId == authorisation.Id).OrderBy(b => b.ExpectedArrival).ToListAsync(cancellationToken);
        var airline = await session.Query<AirlineEvent>().Where(a => a.AuthorisationId == authorisation.Id).OrderBy(a => a.EventTime).ToListAsync(cancellationToken);
        var discrepancies = await session.Query<MovementDiscrepancy>().Where(d => d.AuthorisationId == authorisation.Id).OrderByDescending(d => d.DetectedAt).ToListAsync(cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "movement.history-viewed", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Purpose: "movement-compliance"), cancellationToken);
        return new MovementHistoryView(
            authorisation.Id,
            authorisation.AuthorisationNumber,
            result.PermittedDaysPerStay,
            authorisation.StayExtensionDays,
            rules,
            events.Select(e => new MovementEventView(e.Source, e.SourceEventId, e.Direction, e.EventTime, e.SourceTimeZone, e.Checkpoint, e.DocumentReference, e.State, e.CorrectsSourceEventId, e.IngestedAt)).ToList(),
            result.Stays,
            bookings.Select(b => new BookingInput(b.Source, b.SourceRecordId, b.BookingReference, "(protected)", b.DocumentIssuingCountry, b.ExpectedArrival, b.ExpectedDeparture, b.InboundFlight)).ToList(),
            airline.Select(a => new AirlineEventInput(a.Source, a.SourceEventId, a.Flight, a.EventType, a.EventTime, "(protected)", a.DocumentIssuingCountry)).ToList(),
            discrepancies.Select(d => ToView(d, authorisation.AuthorisationNumber)).ToList());
    }

    /// <summary>
    /// What this country may release about a subject's movement (FR-MOV-013..015): a summary of its own
    /// jurisdiction only, with coverage, completeness and limitations stated. Never raw events.
    /// </summary>
    public async Task<MovementComplianceSummary> SummaryAsync(string subjectId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var authorisations = await session.Query<Authorisation>().Where(a => a.SubjectId == subjectId).ToListAsync(cancellationToken);
        var stays = new List<Stay>();
        var sources = new HashSet<string>(StringComparer.Ordinal);
        foreach (var authorisation in authorisations)
        {
            var (result, _, events) = await EvaluateAsync(authorisation, cancellationToken);
            stays.AddRange(result.Stays);
            sources.UnionWith(events.Select(e => e.Source));
        }

        var ids = authorisations.Select(a => a.Id).ToList();
        var discrepancies = ids.Count == 0 ? [] : await session.Query<MovementDiscrepancy>().Where(d => ids.Contains(d.AuthorisationId)).ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var exitComplete = stays.All(s => !s.Open || s.Days > 0) && discrepancies.All(d => d.Kind != DiscrepancyKind.ExitNotRecorded || d.Status != DiscrepancyStatus.Open);
        return new MovementComplianceSummary(
            node.CountryValue,
            authorisations.Count == 0 ? null : DateOnly.FromDateTime(authorisations.Min(a => a.ValidFrom).UtcDateTime),
            DateOnly.FromDateTime(now.UtcDateTime),
            sources.Order(StringComparer.Ordinal).ToList(),
            exitComplete,
            stays.Count(s => !(s.Open && s.Days == 0)),
            stays.Sum(s => s.Days),
            discrepancies.Count(d => d.Status == DiscrepancyStatus.Open),
            discrepancies.Count(d => d.Status == DiscrepancyStatus.Established),
            now,
            [
                $"Covers {node.CountryValue} only; it says nothing about other participating countries.",
                "Counts border events from the national border system only; airline and booking data are not evidence of travel.",
                "Open discrepancies are under review and are not violations.",
                exitComplete ? "Exit data is complete for the recorded stays." : "Exit data is incomplete for at least one stay.",
            ]);
    }

    private async Task<(ComplianceResult Result, StayRules Rules, IReadOnlyList<MovementEvent> Events)> EvaluateAsync(Authorisation authorisation, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(authorisation.ApplicationId, cancellationToken);
        var product = application is null ? null : await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
        var definition = product is null ? null : ProductDefinition.Parse(product.DefinitionJson);
        var rules = definition?.Stay ?? new StayRules();
        var events = await session.Query<MovementEvent>().Where(e => e.AuthorisationId == authorisation.Id).OrderBy(e => e.EventTime).ToListAsync(cancellationToken);
        var bookings = await session.Query<PassengerBooking>().Where(b => b.AuthorisationId == authorisation.Id).ToListAsync(cancellationToken);
        var airline = await session.Query<AirlineEvent>().Where(a => a.AuthorisationId == authorisation.Id).ToListAsync(cancellationToken);
        var result = StayCalculator.Evaluate(
            events.Where(e => e.State == MovementState.Active).Select(e => new MovementPoint(e.SourceEventId, e.Direction, e.EventTime, e.SourceTimeZone)).ToList(),
            bookings.Select(b => new BookingPoint(b.SourceRecordId, b.ExpectedArrival, b.InboundFlight)).ToList(),
            airline.Select(a => new AirlinePoint(a.Flight, a.EventType, a.EventTime)).ToList(),
            definition?.MaxStayDays ?? 30,
            authorisation.StayExtensionDays,
            rules,
            timeProvider.GetUtcNow(),
            authorisation.MaxEntries);
        return (result, rules, events);
    }

    private async Task<Authorisation?> MatchAuthorisationAsync(string lookup, string issuing, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var candidates = await unitOfWork.Session.Query<Authorisation>()
            .Where(a => a.DocumentNumberLookup == lookup && a.DocumentIssuingCountry == issuing)
            .OrderByDescending(a => a.ValidFrom).ToListAsync(cancellationToken);
        return candidates.FirstOrDefault(a => a.ValidFrom <= at && at <= a.ValidUntil.AddDays(365)) ?? candidates.FirstOrDefault();
    }

    private static string Mask(string number)
    {
        var value = number.Trim().ToUpperInvariant();
        return value.Length <= 4 ? new string('*', value.Length) : $"{new string('*', value.Length - 4)}{value[^4..]}";
    }

    private static void Require(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw ServiceProblemException.Invalid(field, "required");
        }
    }

    private static DiscrepancyView ToView(MovementDiscrepancy d, string number) =>
        new(d.Id, d.AuthorisationId, number, d.Kind, d.Detail, d.Status, d.DetectedAt, d.ReviewedBy, d.ReviewNote, d.ReviewedAt);
}
