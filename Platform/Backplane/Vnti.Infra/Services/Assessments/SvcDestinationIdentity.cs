using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Assessments;

/// <summary>One check the destination's identity provider reports (for example Liveness, FaceMatch, ChipPassiveAuthentication).</summary>
public sealed record IdentityCheckOutcome(string Kind, string Outcome, decimal? Confidence = null);

/// <summary>The provider's signed result for one session (ADR-034).</summary>
public sealed record IdentitySessionResult(string Reference, string SessionId, IReadOnlyList<IdentityCheckOutcome> Checks);

/// <summary>
/// ADR-034: the destination's own identity verification of a traveller, run as the workflow activity
/// <see cref="WorkflowActivities.DestinationIdentity"/>. The node opens a session with its country's provider, the traveller
/// completes it through the link on their application, and the provider posts the outcomes back, signed. VNTI never
/// receives the images or the chip face; it records one activity result from the outcomes.
/// </summary>
public sealed class SvcDestinationIdentity(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, IIdentitySessionProvider provider, NodeSettings node, Settings.SvcCountrySettings settings, TimeProvider timeProvider)
{
    public const string Actor = "identity-provider";
    public const string SignatureHeader = "X-Vnti-Signature";
    public const string Pending = "pending";
    private const string ProviderName = "node-identity";

    public static bool IsFirstVisit(SubmissionPackageV1 package) =>
        package.Applicant.VettingBasis == VettingBases.FirstVisit || package.Evidence.Any(e => e.VettingBasis == VettingBases.FirstVisit);

    /// <summary>
    /// Opens the session and sends the traveller the link. Returns false when the provider could not be reached: the
    /// activity then records unavailable and the run continues (an officer decides).
    /// </summary>
    public async Task<bool> StartAsync(DestinationApplication application, SubmissionPackageV1 package, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        IdentitySession session;
        try
        {
            session = await provider.StartAsync(new IdentitySessionRequest(
                Reference(application),
                package.Document.DocumentType,
                package.Document.IssuingCountry,
                package.Document.Number,
                package.Applicant.GivenNames,
                package.Applicant.Surname,
                package.Applicant.DateOfBirth,
                package.Applicant.Nationality,
                new Uri(node.IntegrationBaseUrl, "identity/v1/sessions/result")), cancellationToken);
        }
        catch (ProviderUnavailableException)
        {
            await unitOfWork.Session.SaveAsync(ExternalCheck.Create(Guid.CreateVersion7(), application.Id, WorkflowActivities.DestinationIdentity, CheckStatus.Unavailable, ProviderName, null, "unavailable", "the identity provider could not be reached", now), cancellationToken);
            return false;
        }

        await unitOfWork.Session.SaveAsync(ExternalCheck.Create(Guid.CreateVersion7(), application.Id, WorkflowActivities.DestinationIdentity, CheckStatus.Completed, ProviderName, session.SessionId, Pending, "waiting for the traveller to complete the session", now), cancellationToken);
        await caseStatus.NotifyHomeAsync(application, new StatusExtras(
            NextAction: $"Verify your identity for {node.CountryValue}: read your passport chip and take a selfie in the destination's verification session.",
            IdentityCheckUrl: session.SessionUrl.ToString()), cancellationToken);
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(Actor, "identity.session-opened", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(DestinationApplication), TargetId: application.Id.ToString(), CorrelationId: application.HomeDraftId.ToString()), cancellationToken);
        return true;
    }

    /// <summary>
    /// Records the provider's outcomes as the activity's result: failed when any check failed, passed when every check
    /// passed and a face match is among them, review otherwise. Returns the application id, or null when no session
    /// with this reference is waiting.
    /// </summary>
    public async Task<Guid?> ApplyResultAsync(IdentitySessionResult result, CancellationToken cancellationToken)
    {
        if (!Guid.TryParseExact(result.Reference, "N", out var applicationId))
        {
            return null;
        }

        var session = unitOfWork.Session;
        var opened = await session.Query<ExternalCheck>()
            .Where(c => c.ApplicationId == applicationId && c.CheckKind == WorkflowActivities.DestinationIdentity && c.ProviderReference == result.SessionId)
            .OrderByDescending(c => c.CompletedAt).FirstOrDefaultAsync(cancellationToken);
        if (opened is null || opened.ResultCode != Pending)
        {
            return null;
        }

        var (outcome, detail) = Evaluate(result.Checks, (await settings.ActiveAsync(cancellationToken)).Body.Evidence?.MinFaceMatchConfidence);
        await session.SaveAsync(ExternalCheck.Create(Guid.CreateVersion7(), applicationId, WorkflowActivities.DestinationIdentity, CheckStatus.Completed, ProviderName, result.SessionId, outcome, detail, timeProvider.GetUtcNow()), cancellationToken);
        var application = await session.GetAsync<DestinationApplication>(applicationId, cancellationToken);
        await caseStatus.NotifyHomeAsync(application, new StatusExtras(NextAction: null), cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(Actor, "identity.session-result", AuditOutcomes.Succeeded, node.CountryValue, TargetType: nameof(DestinationApplication), TargetId: applicationId.ToString(), Reason: $"{outcome}: {detail}", CorrelationId: application.HomeDraftId.ToString()), cancellationToken);
        return applicationId;
    }

    public static (string Outcome, string Detail) Evaluate(IReadOnlyList<IdentityCheckOutcome> checks, decimal? minFaceMatch = null)
    {
        var summary = string.Join(", ", checks.Select(c => $"{c.Kind} {c.Outcome}"));
        if (checks.Any(c => string.Equals(c.Outcome, "failed", StringComparison.OrdinalIgnoreCase)))
        {
            return (ActivityResults.Failed, summary);
        }

        if (checks.Count == 0 || checks.Any(c => !string.Equals(c.Outcome, "passed", StringComparison.OrdinalIgnoreCase)))
        {
            return (ActivityResults.Review, checks.Count == 0 ? "the provider reported no checks" : summary);
        }

        // ADR-039: a country may set a minimum face match confidence; a lower reported match goes to an officer.
        if (minFaceMatch is { } floor && checks.Any(c => string.Equals(c.Kind, "FaceMatch", StringComparison.OrdinalIgnoreCase) && c.Confidence is { } confidence && confidence < floor))
        {
            return (ActivityResults.Review, $"{summary}; face match below this country's minimum {floor}");
        }

        return checks.Any(c => string.Equals(c.Kind, "FaceMatch", StringComparison.OrdinalIgnoreCase))
            ? (ActivityResults.Passed, summary)
            : (ActivityResults.Review, $"{summary}; no face match reported");
    }

    public static string Reference(DestinationApplication application) => application.Id.ToString("N");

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
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"identity.{timestamp}.{body}")));
}
