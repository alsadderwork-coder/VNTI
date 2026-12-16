using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.EventHandlers;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Authorisations;

/// <summary>Where the national ETA or eVisa system stands on a linked authorisation (ADR-033 R2).</summary>
public sealed record NationalSyncView(BorderSyncState State, string? Reference, int Revision, int? SyncedRevision, DateTimeOffset? SyncedAt, int Attempts, DateTimeOffset? NextAttemptAt, string? Error)
{
    public static NationalSyncView? Of(Authorisation a) => a.NationalLinked
        ? new(SvcNationalAuthorisation.StateOf(a), a.NationalReference, a.NationalRevision, a.NationalSyncedRevision, a.NationalSyncedAt, a.NationalSyncAttempts, a.NationalSyncDueAt, a.NationalSyncError)
        : null;
}

/// <summary>A revocation notified by the national system through its signed callback (ADR-033 R2).</summary>
public sealed record NationalRevocationInput(string Reference, string Status, string? Reason);

/// <summary>
/// Registration of linked authorisations in the destination's national ETA or eVisa system (ADR-033 R2).
/// Same model as the border write-back: every change raises the revision and is attempted at once
/// through a local message; a failure is kept with its error and retried with exponential backoff. A
/// grant is never lost: until the national reference exists, verification answers pending-national.
/// </summary>
public sealed class SvcNationalAuthorisation(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, INationalAuthorisationProvider national, NodeSettings node, TimeProvider timeProvider)
{
    public const string Actor = "national-system";
    public const string SignatureHeader = "X-Vnti-Signature";
    private const int Batch = 50;

    public static BorderSyncState StateOf(Authorisation authorisation) =>
        authorisation.NationalSyncedRevision == authorisation.NationalRevision ? BorderSyncState.Synced
        : authorisation.NationalSyncAttempts > 0 ? BorderSyncState.Failing
        : BorderSyncState.Pending;

    /// <summary>A linked authorisation is pending until the national system has registered it (A73).</summary>
    public static bool IsPending(Authorisation authorisation) => authorisation.NationalLinked && authorisation.NationalReference is null;

    /// <summary>Called inside the transaction that changed the authorisation; does nothing for an unlinked one.</summary>
    public async Task MarkChangedAsync(Authorisation authorisation, string correlationId, CancellationToken cancellationToken)
    {
        if (!authorisation.NationalLinked)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        authorisation.NationalRevision++;
        authorisation.NationalSyncDueAt = now;
        authorisation.NationalSyncAttempts = 0;
        authorisation.NationalSyncError = null;
        await unitOfWork.Session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.NationalAuthorisationSync, MessagePurposes.ApplicationProcessing, correlationId, new NationalAuthorisationSyncV1(authorisation.Id), now, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> DueAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return await unitOfWork.Session.Query<Authorisation>()
            .Where(a => a.NationalSyncDueAt != null && a.NationalSyncDueAt <= now)
            .OrderBy(a => a.NationalSyncDueAt).Select(a => a.Id).Take(Batch).ToListAsync(cancellationToken);
    }

    public async Task SyncAsync(Guid authorisationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var authorisation = await session.GetAsync<Authorisation>(authorisationId, LockMode.Upgrade, cancellationToken);
        if (authorisation is null || !authorisation.NationalLinked || authorisation.NationalSyncDueAt is null || authorisation.NationalSyncedRevision == authorisation.NationalRevision)
        {
            return;
        }

        var application = await session.GetAsync<DestinationApplication>(authorisation.ApplicationId, cancellationToken);
        var documentNumber = authorisation.DocumentNumberProtected is { } protectedNumber ? caseStatus.Protector.Unprotect(protectedNumber) : null;
        if (documentNumber is null)
        {
            authorisation.NationalSyncDueAt = null;
            authorisation.NationalSyncError = "no document number left to send";
            return;
        }

        var record = new NationalAuthorisationRecord(
            authorisation.AuthorisationNumber,
            authorisation.NationalRevision,
            authorisation.Status.ToString(),
            authorisation.ProductCode,
            authorisation.ValidFrom,
            authorisation.ValidUntil,
            authorisation.DocumentType,
            authorisation.DocumentIssuingCountry,
            documentNumber,
            application.Nationality);

        var now = timeProvider.GetUtcNow();
        try
        {
            authorisation.NationalReference = await national.RegisterAsync(record, cancellationToken);
            authorisation.NationalSyncedRevision = record.Revision;
            authorisation.NationalSyncedAt = now;
            authorisation.NationalSyncDueAt = null;
            authorisation.NationalSyncAttempts = 0;
            authorisation.NationalSyncError = null;
            await audit.AppendAsync(session, new AuditEntry(Actor, "national.registered", AuditOutcomes.Succeeded, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"revision {record.Revision} {record.Status}"), cancellationToken);
        }
        catch (ProviderUnavailableException)
        {
            authorisation.NationalSyncAttempts++;
            authorisation.NationalSyncError = "national system unavailable";
            var backoff = TimeSpan.FromMinutes(Math.Pow(2, Math.Min(authorisation.NationalSyncAttempts - 1, 10)));
            authorisation.NationalSyncDueAt = now + (backoff < SvcBorderWriteBack.MaxBackoff ? backoff : SvcBorderWriteBack.MaxBackoff);
            await audit.AppendAsync(session, new AuditEntry(Actor, "national.registration-failed", AuditOutcomes.Failed, TargetType: nameof(Authorisation), TargetId: authorisation.Id.ToString(), Reason: $"revision {record.Revision}, attempt {authorisation.NationalSyncAttempts}"), cancellationToken);
        }
    }

    /// <summary>The linked authorisation the national system's reference names, if any.</summary>
    public async Task<Authorisation?> FindByReferenceAsync(string reference, CancellationToken cancellationToken) =>
        await unitOfWork.Session.Query<Authorisation>().SingleOrDefaultAsync(a => a.NationalLinked && a.NationalReference == reference, cancellationToken);

    /// <summary>
    /// Callback signature: HMAC-SHA256 over "national.timestamp.body" with the node's integration secret,
    /// five minute tolerance, constant-time compare. The prefix keeps it distinct from other signed feeds.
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

    public static string Sign(string secret, string timestamp, string body) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"national.{timestamp}.{body}")));
}
