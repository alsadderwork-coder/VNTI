using System.Text.Json;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Exchange;

public sealed record HomeAttestationCaseView(
    Guid Id,
    Guid RequestId,
    string ApplicantName,
    DateOnly DateOfBirth,
    string Nationality,
    string DocumentIssuingCountry,
    string DocumentNumber,
    DateOnly DocumentExpiresOn,
    string ChipStatus,
    IReadOnlyList<EvidenceSummary> Evidence,
    HomeAttestationStatus Status,
    DateTimeOffset ReceivedAt,
    string? DecidedBy,
    string? Reason,
    DateTimeOffset? DecidedAt,
    DateTimeOffset? ExpiresAt);

public sealed record HomeAttestationIssueInput(int? ValidityDays, string? Note);

/// <summary>
/// Home-country attestations (ADR-028). This country receives its own citizens' requests, an officer
/// with the decide permission issues or refuses them, and the node signs the attestation with its
/// federation key so any destination can check it against the trust bundle. Never a decision for a destination.
/// </summary>
public sealed class SvcHomeAttestations(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, ISourceAttestations attestations, NodeSettings node, TimeProvider timeProvider)
{
    private const string Actor = "home-attestation";

    public async Task ReceiveAsync(HomeAttestationRequestV1 request, string home, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        if (await session.Query<HomeAttestationCase>().AnyAsync(c => c.RequestId == request.RequestId, cancellationToken))
        {
            return;
        }

        var programme = node.Programme;
        var refusal = !programme.HomeAttestation
            ? "this country does not offer home-country attestations"
            : request.Applicant.Nationality != programme.NationalityCode || request.Document.IssuingCountry != programme.NationalityCode
                ? $"only holders of a {programme.NationalityCode} passport can ask {node.CountryValue} for an attestation"
                : null;
        if (refusal is not null)
        {
            // Not a judgement about the person: the request reached a country that cannot answer it. Nothing is stored.
            await audit.AppendAsync(session, new AuditEntry(Actor, "home-attestation.not-accepted", AuditOutcomes.Denied, TargetType: nameof(HomeAttestationCase), TargetId: request.RequestId.ToString(), Reason: refusal, Purpose: MessagePurposes.HomeAttestation), cancellationToken);
            await SendResultAsync(home, new HomeAttestationResultV1(request.RequestId, HomeAttestationOutcomes.Refused, null, null, refusal, timeProvider.GetUtcNow()), cancellationToken);
            return;
        }

        var protector = caseStatus.Protector;
        var row = HomeAttestationCase.Create(
            Guid.CreateVersion7(),
            node.CountryValue,
            request.RequestId,
            request.SubjectId,
            protector.Protect(JsonSerializer.Serialize(request, Outbox.JsonOptions)),
            protector.Protect($"{request.Applicant.GivenNames} {request.Applicant.Surname}"),
            request.Applicant.Nationality,
            timeProvider.GetUtcNow());
        row.HomeDeployment = home;
        await session.SaveAsync(row, cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(Actor, "home-attestation.received", AuditOutcomes.Succeeded, TargetType: nameof(HomeAttestationCase), TargetId: row.Id.ToString(), Purpose: MessagePurposes.HomeAttestation, CorrelationId: request.RequestId.ToString()), cancellationToken);
    }

    public async Task<IReadOnlyList<HomeAttestationCaseView>> ListAsync(bool openOnly, string actor, CancellationToken cancellationToken)
    {
        var query = unitOfWork.Session.Query<HomeAttestationCase>();
        if (openOnly)
        {
            query = query.Where(c => c.Status == HomeAttestationStatus.Pending);
        }

        var rows = await query.OrderBy(c => c.ReceivedAt).Take(200).ToListAsync(cancellationToken);
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "home-attestation.listed", AuditOutcomes.Succeeded, TargetType: nameof(HomeAttestationCase), Reason: $"{rows.Count} case(s)", Purpose: MessagePurposes.HomeAttestation), cancellationToken);
        return rows.Select(View).ToList();
    }

    public async Task<HomeAttestationCaseView> IssueAsync(Guid id, HomeAttestationIssueInput input, string actor, CancellationToken cancellationToken)
    {
        var row = await PendingAsync(id, cancellationToken);
        var request = ReadRequest(row);
        var maxDays = node.Programme.HomeAttestationMaxDays;
        var days = input.ValidityDays ?? maxDays;
        if (days < 1 || days > maxDays)
        {
            throw ServiceProblemException.Invalid("validityDays", $"validity must be between 1 and {maxDays} days");
        }

        var now = timeProvider.GetUtcNow();
        var passportEnd = new DateTimeOffset(request.Document.ExpiresOn.ToDateTime(new TimeOnly(23, 59, 59)), TimeSpan.Zero);
        if (passportEnd <= now)
        {
            throw ServiceProblemException.Conflict("document-expired", "the passport in the request has expired; the traveller must ask again with a valid passport");
        }

        var expires = now.AddDays(days) < passportEnd ? now.AddDays(days) : passportEnd;
        var attestationId = Guid.CreateVersion7();
        var body = new HomeAttestationBody(
            attestationId,
            node.CountryValue,
            request.Applicant.Nationality,
            [HomeAttestationStatements.Citizen, HomeAttestationStatements.NoConvictionOnRecord],
            HomeAttestationBody.Digest(attestationId, request.Document.IssuingCountry, request.Document.Number, request.Applicant.DateOfBirth),
            now,
            expires);
        var jws = attestations.SignHomeAttestation(attestationId, JsonSerializer.SerializeToElement(body, Outbox.JsonOptions), expires);

        row.Status = HomeAttestationStatus.Issued;
        row.DecidedBy = actor;
        row.DecidedAt = now;
        row.Reason = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        row.AttestationId = attestationId;
        row.Attestation = jws;
        row.ExpiresAt = expires;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "home-attestation.issued", AuditOutcomes.Succeeded, TargetType: nameof(HomeAttestationCase), TargetId: row.Id.ToString(), Reason: $"valid until {expires:yyyy-MM-dd}", Purpose: MessagePurposes.HomeAttestation, CorrelationId: row.RequestId.ToString()), cancellationToken);
        await SendResultAsync(row.HomeDeployment, new HomeAttestationResultV1(row.RequestId, HomeAttestationOutcomes.Issued, jws, expires, null, now), cancellationToken);
        return View(row);
    }

    public async Task<HomeAttestationCaseView> RefuseAsync(Guid id, string reason, string actor, CancellationToken cancellationToken)
    {
        var text = RequireReason(reason);
        var row = await PendingAsync(id, cancellationToken);
        var now = timeProvider.GetUtcNow();
        row.Status = HomeAttestationStatus.Refused;
        row.DecidedBy = actor;
        row.DecidedAt = now;
        row.Reason = text;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "home-attestation.refused", AuditOutcomes.Succeeded, TargetType: nameof(HomeAttestationCase), TargetId: row.Id.ToString(), Reason: text, Purpose: MessagePurposes.HomeAttestation, CorrelationId: row.RequestId.ToString()), cancellationToken);
        await SendResultAsync(row.HomeDeployment, new HomeAttestationResultV1(row.RequestId, HomeAttestationOutcomes.Refused, null, null, text, now), cancellationToken);
        return View(row);
    }

    /// <summary>
    /// Withdraws an issued attestation. The Home stops sending it with new applications; destinations that
    /// already received it decide for themselves (their authorisations are not touched).
    /// </summary>
    public async Task<HomeAttestationCaseView> RevokeAsync(Guid id, string reason, string actor, CancellationToken cancellationToken)
    {
        var text = RequireReason(reason);
        var row = await unitOfWork.Session.GetAsync<HomeAttestationCase>(id, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("home attestation");
        if (row.Status != HomeAttestationStatus.Issued)
        {
            throw ServiceProblemException.Conflict("not-issued", "only an issued attestation can be revoked");
        }

        var now = timeProvider.GetUtcNow();
        row.Status = HomeAttestationStatus.Revoked;
        row.Reason = text;
        await audit.AppendAsync(unitOfWork.Session, new AuditEntry(actor, "home-attestation.revoked", AuditOutcomes.Succeeded, TargetType: nameof(HomeAttestationCase), TargetId: row.Id.ToString(), Reason: text, Purpose: MessagePurposes.HomeAttestation, CorrelationId: row.RequestId.ToString()), cancellationToken);
        await SendResultAsync(row.HomeDeployment, new HomeAttestationResultV1(row.RequestId, HomeAttestationOutcomes.Revoked, null, null, text, now), cancellationToken);
        return View(row);
    }

    private async Task<HomeAttestationCase> PendingAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await unitOfWork.Session.GetAsync<HomeAttestationCase>(id, LockMode.Upgrade, cancellationToken) ?? throw ServiceProblemException.NotFound("home attestation");
        return row.Status == HomeAttestationStatus.Pending ? row : throw ServiceProblemException.Conflict("decided", "this request is already decided");
    }

    private static string RequireReason(string? reason) =>
        string.IsNullOrWhiteSpace(reason) || reason.Length > 1000
            ? throw ServiceProblemException.Invalid("reason", "a reason of up to 1000 characters is required")
            : reason.Trim();

    private Task SendResultAsync(string home, HomeAttestationResultV1 result, CancellationToken cancellationToken) =>
        unitOfWork.Session.EnqueueAsync(home, MessageTypes.HomeAttestationResult, MessagePurposes.HomeAttestation, result.RequestId.ToString(), result, timeProvider.GetUtcNow(), cancellationToken);

    private HomeAttestationRequestV1 ReadRequest(HomeAttestationCase row) =>
        JsonSerializer.Deserialize<HomeAttestationRequestV1>(caseStatus.Protector.Unprotect(row.RequestProtected), Outbox.JsonOptions)
        ?? throw new InvalidOperationException("Empty home attestation request.");

    private HomeAttestationCaseView View(HomeAttestationCase row)
    {
        var request = ReadRequest(row);
        return new HomeAttestationCaseView(
            row.Id,
            row.RequestId,
            caseStatus.Protector.Unprotect(row.ApplicantNameProtected),
            request.Applicant.DateOfBirth,
            row.Nationality,
            request.Document.IssuingCountry,
            request.Document.Number,
            request.Document.ExpiresOn,
            request.Document.ChipStatus,
            request.Evidence,
            row.Status,
            row.ReceivedAt,
            row.DecidedBy,
            row.Reason,
            row.DecidedAt,
            row.ExpiresAt);
    }
}

/// <summary>Publishes this country's profile to every member's traveller home service (ADR-028): participation, home attestation, fast-track lanes.</summary>
public sealed class SvcCountryProfile(UnitOfWork unitOfWork, NodeSettings node, IMemberDirectory directory, Settings.CountrySettingsCache settings, TimeProvider timeProvider)
{
    /// <summary>The profile as configured, with the ADR-049 preferences of the settings version in force.</summary>
    public async Task<CountryProfileV1> CurrentAsync(CancellationToken cancellationToken, Settings.CountrySettingsBody? body = null)
    {
        var programme = node.Programme;
        var applications = (body ?? (await settings.GetAsync(cancellationToken)).Body).Applications ?? new Settings.ApplicationPreferences();
        return new CountryProfileV1(node.CountryValue, programme.Participation, programme.HomeAttestation, programme.NationalityCode, programme.FastTrackLanes, timeProvider.GetUtcNow(), [.. programme.LaneRecognition.Select(c => c.ToUpperInvariant()).Order(StringComparer.Ordinal)],
            applications.AcceptNonMemberNationals, applications.PaymentMode, null, applications.ExchangeRates, applications.CardIssue, applications.ReapplyAfterDays, programme.TravellerPortalUrl,
            applications.AcceptPartiallyVerified, applications.TrustOtherConfirmations,
            applications.MinimumAge, applications.MinimumPassportValidityMonths, applications.ChipPassportRequired, applications.ClearanceWindowHours,
            applications.WithheldDocuments?.Select(b => b.Encoded).Distinct(StringComparer.Ordinal).ToList());
    }

    /// <summary>Sends the profile to every home service; <paramref name="body"/> is a settings version activated in this transaction.</summary>
    public async Task PublishAsync(CancellationToken cancellationToken, Settings.CountrySettingsBody? body = null)
    {
        var profile = await CurrentAsync(cancellationToken, body);
        foreach (var home in directory.HomeServices())
        {
            await unitOfWork.Session.EnqueueAsync(home, MessageTypes.CountryProfile, MessagePurposes.CataloguePublication, $"country-profile:{node.CountryValue}", profile, profile.PublishedAt, cancellationToken);
        }
    }
}
