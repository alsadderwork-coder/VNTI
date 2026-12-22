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

/// <summary>Movement summary an older peer may still send in a cross-border answer (FR-MOV-013..015, withdrawn by OP item 16). Kept so old answers read.</summary>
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
/// Movement ingestion in one National Node (FR-MOV). Feeds are idempotent per (source, event id) and tolerate
/// duplicates, delays, corrections, reversals and out-of-order arrival. OP item 16 (BRD-002): stay counting, discrepancy
/// review and extensions were withdrawn; the entry events still count entries used and confirm a partially verified
/// traveller on first entry (ADR-061).
/// </summary>
public sealed class SvcMovement(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, NodeSettings node, TimeProvider timeProvider, Trips.SvcEntryRights entryRights)
{
    public const string SignatureHeader = "X-Vnti-Signature";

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
                if (authorisation.PartiallyVerified && direction == MovementDirection.Entry && !input.Reversal && input.CorrectsSourceEventId is null)
                {
                    await FirstEntryAsync(authorisation, row.EventTime, cancellationToken);
                }

                // ADR-074: an entry uses one entry of the traveller's issued entry right, if the country asked for one.
                if (direction == MovementDirection.Entry && !input.Reversal && input.CorrectsSourceEventId is null)
                {
                    await entryRights.CountEntryAsync(authorisation.ApplicationId, row.EventTime, cancellationToken);
                }
            }
        }

        await audit.AppendAsync(session, new AuditEntry("border-feed", "movement.border-events-ingested", AuditOutcomes.Succeeded, node.CountryValue, Reason: $"{accepted} accepted, {duplicates} duplicates, {linked} linked"), cancellationToken);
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

}
