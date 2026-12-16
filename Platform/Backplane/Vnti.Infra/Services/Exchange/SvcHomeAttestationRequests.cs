using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Integration;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Exchange;

public sealed record HomeAttestationView(Guid Id, string HomeCountry, HomeAttestationRecordStatus Status, DateTimeOffset RequestedAt, DateTimeOffset? DecidedAt, string? Reason, DateTimeOffset? ExpiresAt, bool ForCurrentPassport);

/// <summary>Where the traveller can ask for a home-country attestation: the participating country whose passports carry their nationality.</summary>
public sealed record HomeAttestationOffer(string? HomeCountry, string Nationality, bool Available);

/// <summary>
/// Home-country attestations on the traveller side (ADR-028). The traveller asks the participating
/// country of their nationality; the home service sends only the consented data, under that country's subject id,
/// and keeps the signed result to forward with applications whose product accepts or requires it.
/// </summary>
public sealed class SvcHomeAttestationRequests(
    UnitOfWork vault,
    SvcAudit vaultAudit,
    SvcProfile profiles,
    SvcCatalogue catalogue,
    SvcSubmissions submissions,
    TimeProvider timeProvider)
{
    /// <summary>The fields a home country receives with a request.</summary>
    public const string DisclosedFields = "givenNames,surname,dateOfBirth,nationality,document.type,document.issuingCountry,document.number,document.expiresOn,document.chipStatus,evidence.summary";

    public async Task<HomeAttestationOffer> OfferAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var nationality = traveller.Nationality ?? string.Empty;
        var home = await catalogue.HomeCountryForAsync(nationality, cancellationToken);
        return new HomeAttestationOffer(home?.Id, nationality, home is not null);
    }

    public async Task<IReadOnlyList<HomeAttestationView>> ListAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var document = await profiles.ActiveTravelDocumentAsync(traveller.Id, cancellationToken);
        var rows = await vault.Session.Query<HomeAttestationRecord>().Where(r => r.TravellerId == traveller.Id).OrderByDescending(r => r.RequestedAt).ToListAsync(cancellationToken);
        return rows.Select(r => View(r, document?.Id)).ToList();
    }

    public async Task<HomeAttestationView> RequestAsync(Guid accountId, bool consentGiven, CancellationToken cancellationToken)
    {
        if (!consentGiven)
        {
            throw ServiceProblemException.Invalid("consent", "consent to send your details to your home country is required");
        }

        var session = vault.Session;
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        if (traveller.Status != ProfileStatus.Active)
        {
            throw ServiceProblemException.Conflict("profile-not-active", "complete identity verification first");
        }

        var document = await profiles.ActiveTravelDocumentAsync(traveller.Id, cancellationToken)
            ?? throw ServiceProblemException.Conflict("no-document", "add a valid passport first");
        var personal = profiles.ReadPersonal(traveller)!;
        var home = await catalogue.HomeCountryForAsync(personal.Nationality, cancellationToken)
            ?? throw ServiceProblemException.Conflict("no-home-country", $"no participating country offers attestations for {personal.Nationality} passports");
        if (document.IssuingCountry != personal.Nationality)
        {
            throw ServiceProblemException.Conflict("not-national-passport", "a home-country attestation is for a passport issued by your country of nationality");
        }

        if (await session.Query<HomeAttestationRecord>().AnyAsync(r => r.TravellerId == traveller.Id && r.Status == HomeAttestationRecordStatus.Requested, cancellationToken))
        {
            throw ServiceProblemException.Conflict("pending", "a request to your home country is already open");
        }

        var now = timeProvider.GetUtcNow();
        var record = HomeAttestationRecord.Create(Guid.CreateVersion7(), traveller.Id, document.Id, home.Id, now);
        await session.SaveAsync(record, cancellationToken);
        var consent = ConsentRecord.Create(Guid.CreateVersion7(), traveller.Id, home.Id, record.Id, MessagePurposes.HomeAttestation, DisclosedFields, now);
        await session.SaveAsync(consent, cancellationToken);

        var (subjectId, documentData, evidence) = await submissions.DisclosureForAsync(traveller.Id, document, home.Id, cancellationToken);
        var request = new HomeAttestationRequestV1(
            record.Id,
            subjectId,
            new ApplicantData(personal.GivenNames, personal.Surname, personal.DateOfBirth, personal.Nationality),
            documentData with { Chip = null },
            evidence,
            consent.Id,
            now);
        await session.EnqueueAsync(Deployments.Node(home.Id), MessageTypes.HomeAttestationRequest, MessagePurposes.HomeAttestation, record.Id.ToString(), request, now, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "home-attestation.requested", AuditOutcomes.Succeeded, home.Id, TargetType: nameof(HomeAttestationRecord), TargetId: record.Id.ToString(), Purpose: MessagePurposes.HomeAttestation), cancellationToken);
        return View(record, document.Id);
    }

    /// <summary>Applies the home node's answer. Only the country the request went to may answer it.</summary>
    public async Task ApplyResultAsync(string sender, HomeAttestationResultV1 result, CancellationToken cancellationToken)
    {
        var record = await vault.Session.GetAsync<HomeAttestationRecord>(result.RequestId, LockMode.Upgrade, cancellationToken);
        if (record is null || Deployments.Node(record.HomeCountry) != sender)
        {
            throw new InvalidOperationException($"{sender} may not answer home attestation request {result.RequestId}.");
        }

        var now = timeProvider.GetUtcNow();
        switch (result.Outcome)
        {
            case HomeAttestationOutcomes.Issued when record.Status == HomeAttestationRecordStatus.Requested && result.Attestation is not null && result.ExpiresAt is not null:
                record.Status = HomeAttestationRecordStatus.Issued;
                record.Attestation = result.Attestation;
                record.ExpiresAt = result.ExpiresAt;
                record.DecidedAt = result.OccurredAt;
                break;
            case HomeAttestationOutcomes.Refused when record.Status == HomeAttestationRecordStatus.Requested:
                record.Status = HomeAttestationRecordStatus.Refused;
                record.Reason = result.Reason;
                record.DecidedAt = result.OccurredAt;
                break;
            case HomeAttestationOutcomes.Revoked when record.Status == HomeAttestationRecordStatus.Issued:
                record.Status = HomeAttestationRecordStatus.Revoked;
                record.Reason = result.Reason;
                break;
            default:
                await vaultAudit.AppendAsync(vault.Session, new AuditEntry(sender, "home-attestation.result-ignored", AuditOutcomes.Denied, record.HomeCountry, TargetType: nameof(HomeAttestationRecord), TargetId: record.Id.ToString(), Reason: $"{result.Outcome} while {record.Status}"), cancellationToken);
                return;
        }

        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(sender, $"home-attestation.{result.Outcome.ToLowerInvariant()}", AuditOutcomes.Succeeded, record.HomeCountry, TargetType: nameof(HomeAttestationRecord), TargetId: record.Id.ToString(), Purpose: MessagePurposes.HomeAttestation), cancellationToken);
        var traveller = await vault.Session.GetAsync<Traveller>(record.TravellerId, cancellationToken);
        var body = result.Outcome switch
        {
            HomeAttestationOutcomes.Issued => $"{record.HomeCountry} issued your home-country attestation, valid until {record.ExpiresAt:yyyy-MM-dd}. Destinations that accept it will receive it with your applications.",
            HomeAttestationOutcomes.Refused => $"{record.HomeCountry} did not issue a home-country attestation: {record.Reason}",
            _ => $"{record.HomeCountry} withdrew your home-country attestation: {record.Reason}. It will no longer be sent with new applications.",
        };
        await vault.Session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.NotifyTraveller, MessagePurposes.TravellerNotification, record.Id.ToString(), new NotifyTravellerV1(traveller.AccountId, "Home-country attestation", body), now, cancellationToken);
    }

    private static HomeAttestationView View(HomeAttestationRecord r, Guid? currentDocumentId) =>
        new(r.Id, r.HomeCountry, r.Status, r.RequestedAt, r.DecidedAt, r.Reason, r.ExpiresAt, r.DocumentId == currentDocumentId);
}
