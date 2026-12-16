using System.Text.Json;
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
using Vnti.Infra.Security;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Cards;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Applications;

/// <param name="SealedAnswers">ADR-037: answers the traveller's app sealed to the destination node's key, in place of <paramref name="Answers"/>.</param>
public sealed record SubmissionItem(string Destination, string ProductCode, bool Expedited, Dictionary<string, string> Answers, bool Priority = false, string? TravelDocument = null, string? SealedAnswers = null);

public sealed record SubmissionInput(IReadOnlyList<SubmissionItem> Items, bool ConsentGiven);

public sealed record DraftView(
    Guid Id,
    Guid SubmissionId,
    string Destination,
    string ProductCode,
    int ProductVersion,
    bool Expedited,
    DraftStatus Status,
    string? ApplicationNumber,
    string? NextAction,
    FeeQuote? Quote,
    string? CheckoutUrl,
    InformationRequestView? InformationRequest,
    string? CredentialJws,
    DateTimeOffset? ValidUntil,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? WalletOffer = null,
    bool Priority = false,
    Guid? RenewsDraftId = null,
    string? IdentityCheckUrl = null);

/// <summary>One valid destination on the combined card (ADR-028): each signed by its own destination.</summary>
public sealed record CardDestination(string Destination, string ProductCode, string? AuthorisationReference, DateTimeOffset? ValidUntil, bool FastTrack, string? FastTrackLanes, string? CredentialJws);

/// <summary>
/// The combined card (ADR-028 decision 2): a view built from separately signed authorisations, not a credential.
/// Verifiers check each destination's own credential.
/// </summary>
public sealed record CombinedCard(string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality, string? DocumentIssuingCountry, string? DocumentNumberMasked, DateOnly? DocumentExpiresOn, IReadOnlyList<CardDestination> Destinations, string? HomeAttestationCountry, DateTimeOffset? HomeAttestationExpiresAt, DateTimeOffset GeneratedAt, CardView? Card = null);

/// <summary>Home settings for the programme features of ADR-028.</summary>
public sealed class HomeProgrammeOptions
{
    public const string Section = "Programme";

    /// <summary>Days before an authorisation expires when the traveller is reminded once.</summary>
    public int ExpiryReminderDays { get; set; } = 90;

    /// <summary>Days before a declared trip's arrival when the traveller is reminded once with its current answer (O15); 0 turns it off.</summary>
    public int TripReminderDays { get; set; } = 2;
}

/// <summary>
/// Multi-destination submission (ADR-021, FR-APP-015): one submission becomes one independent
/// application per destination, each with its own consent, pseudonymous subject id and package.
/// The home keeps a traveller-visible projection of each node's status.
/// </summary>
public sealed class SvcSubmissions(
    UnitOfWork vault,
    SvcAudit vaultAudit,
    SvcProfile profiles,
    SvcCatalogue catalogue,
    SvcTrustStore trustStore,
    SvcFinancialEvidence financialEvidence,
    SvcAttachments attachments,
    FieldProtector protector,
    HomeProgrammeOptions programme,
    HomeSettings settings,
    IMemberDirectory directory,
    TimeProvider timeProvider)
{
    /// <summary>The fields every destination receives (FR-FED minimum disclosure for an application).</summary>
    public static readonly IReadOnlyList<string> DisclosedFields =
    [
        "givenNames", "surname", "dateOfBirth", "nationality", "document.type", "document.issuingCountry", "document.number", "document.expiresOn",
        "document.chipStatus", "evidence.summary", "answers",
    ];

    public const int MaxDestinationsPerSubmission = 10;

    public Task<IReadOnlyList<DraftView>> SubmitAsync(Guid accountId, SubmissionInput input, CancellationToken cancellationToken) =>
        SubmitAsync(accountId, input, renewing: null, cancellationToken);

    private async Task<IReadOnlyList<DraftView>> SubmitAsync(Guid accountId, SubmissionInput input, DestinationDraft? renewing, CancellationToken cancellationToken)
    {
        if (!input.ConsentGiven)
        {
            throw ServiceProblemException.Invalid("consent", "consent to disclose your data to each destination is required");
        }

        if (input.Items is not { Count: > 0 and <= MaxDestinationsPerSubmission })
        {
            throw ServiceProblemException.Invalid("items", $"choose 1 to {MaxDestinationsPerSubmission} destinations");
        }

        if (input.Items.Select(i => i.Destination.ToUpperInvariant()).Distinct().Count() != input.Items.Count)
        {
            throw ServiceProblemException.Invalid("items", "one application per destination in a submission");
        }

        var session = vault.Session;
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        if (traveller.Status != ProfileStatus.Active)
        {
            throw ServiceProblemException.Conflict("profile-not-active", "complete identity verification before applying");
        }

        var personal = profiles.ReadPersonal(traveller)!;
        var document = await profiles.ActiveTravelDocumentAsync(traveller.Id, cancellationToken)
            ?? throw ServiceProblemException.Conflict("no-document", "add a valid passport first");
        var now = timeProvider.GetUtcNow();
        if (document.ExpiresOn <= DateOnly.FromDateTime(now.UtcDateTime))
        {
            throw ServiceProblemException.Conflict("document-expired", "your passport has expired");
        }

        var evidence = await EvidenceForAsync(traveller.Id, document.Id, cancellationToken);
        var financial = await financialEvidence.LatestAssertionsAsync(traveller.Id, cancellationToken);
        var documentData = await DocumentDataAsync(document, cancellationToken);
        var names = await profiles.ReadNamesAsync(traveller.Id, cancellationToken);
        var employer = ReadEmployer(traveller);
        var homeAttestation = await session.Query<HomeAttestationRecord>()
            .Where(r => r.TravellerId == traveller.Id && r.DocumentId == document.Id && r.Status == HomeAttestationRecordStatus.Issued && r.ExpiresAt > now)
            .OrderByDescending(r => r.ExpiresAt)
            .FirstOrDefaultAsync(cancellationToken);
        var submissionId = Guid.CreateVersion7();
        var drafts = new List<DestinationDraft>();

        foreach (var item in input.Items)
        {
            var destination = item.Destination.ToUpperInvariant();
            var product = await catalogue.FindCurrentAsync(destination, item.ProductCode, cancellationToken)
                ?? throw ServiceProblemException.Invalid("product", $"{destination} does not offer {item.ProductCode}");

            // ADR-028, ADR-033 R4: a lanes-only country takes applications for lane enrolment only.
            if (!product.Publication.IsLaneEnrolment && !await catalogue.TakesApplicationsAsync(destination, cancellationToken))
            {
                throw ServiceProblemException.Invalid("lanes-only", $"{destination} provides fast-track lanes only and does not take applications");
            }
            if (item.Expedited && !product.Publication.ExpediteAvailable)
            {
                throw ServiceProblemException.Invalid("expedite", $"{destination} does not offer expedited processing for {item.ProductCode}");
            }

            // ADR-033 R1: the traveller chooses, per destination, the travel document that carries the application.
            var travelType = string.IsNullOrWhiteSpace(item.TravelDocument) ? Core.Services.Identity.DocumentTypes.Passport : item.TravelDocument.Trim().ToUpperInvariant();
            if (!product.Publication.AcceptedTravelDocuments.Contains(travelType))
            {
                throw ServiceProblemException.Invalid("travel-document", $"{destination} does not accept {travelType} for {item.ProductCode}: it accepts {string.Join(", ", product.Publication.AcceptedTravelDocuments)}");
            }

            var carrying = document;
            var carryingData = documentData;
            if (travelType != Core.Services.Identity.DocumentTypes.Passport)
            {
                carrying = await profiles.ActiveDocumentOfTypeAsync(traveller.Id, travelType, cancellationToken)
                    ?? throw ServiceProblemException.Conflict("no-document", $"add your {travelType} document to your profile first");
                if (carrying.ExpiresOn <= DateOnly.FromDateTime(now.UtcDateTime))
                {
                    throw ServiceProblemException.Conflict("document-expired", $"your {travelType} document has expired");
                }

                carryingData = await DocumentDataAsync(carrying, cancellationToken);
            }

            var (answers, sealedAnswers) = AnswersFor(destination, product.ProductCode, product.Publication.Questions, product.Publication.Lookups, item);

            // FR-FIN-002, 015: a product may require financial evidence; it receives only its authorised assertion groups.
            if (product.Publication.FinancialEvidence == FinancialEvidenceModes.Required && financial is null)
            {
                throw ServiceProblemException.Invalid("financial", $"{destination} requires financial evidence: upload a bank statement or connect your bank first");
            }

            var financialGroups = product.Publication.FinancialEvidence is FinancialEvidenceModes.Optional or FinancialEvidenceModes.Required
                ? product.Publication.FinancialAssertions ?? []
                : [];
            var disclosedFinancial = financial is not null && financialGroups.Count > 0 ? financial.Restrict(financialGroups) : null;
            var disclosed = disclosedFinancial is null ? DisclosedFields : [.. DisclosedFields, .. financialGroups.Select(g => $"financial.{g}")];

            // FR-ID-005, FR-ID-006: name variants and supporting documents go only where the product asks for them.
            var identity = product.Publication.Identity;
            var scripts = identity?.NameScripts ?? [];
            var sentNames = names.Where(n => scripts.Contains(n.Script)).Select(n => new NameVariantV1(n.Script, n.Purpose, n.GivenNames, n.Surname, n.TransliterationScheme)).ToList();
            var missingScripts = scripts.Where(s => !sentNames.Any(n => n.Script == s)).ToList();
            if (identity?.NameScriptsRequired == true && missingScripts.Count > 0)
            {
                throw ServiceProblemException.Invalid("names", $"{destination} needs your name in {string.Join(", ", missingScripts)} script: add it to your profile first");
            }

            var supportingTypes = identity?.SupportingDocuments ?? [];
            var supporting = await profiles.ActiveSupportingDocumentsAsync(traveller.Id, supportingTypes, cancellationToken);
            var missingTypes = supportingTypes.Where(t => !supporting.Any(d => d.DocumentType == t)).ToList();
            if (identity?.SupportingDocumentsRequired == true && missingTypes.Count > 0)
            {
                throw ServiceProblemException.Invalid("documents", $"{destination} needs these documents on your profile: {string.Join(", ", missingTypes)}");
            }

            var supportingData = supporting.Count == 0 ? null : supporting.Select(d => new DocumentData(d.DocumentType, d.IssuingCountry, profiles.DecryptNumber(d), d.ExpiresOn, d.ChipStatus.ToString())).ToList();
            if (sentNames.Count > 0)
            {
                disclosed = [.. disclosed, "applicant.names"];
            }

            if (supportingData is not null)
            {
                disclosed = [.. disclosed, "documents.supporting"];
            }

            // ADR-028: a home-country attestation and the employer go only where the product asks for them.
            var attestationMode = product.Publication.HomeAttestation;
            if (attestationMode == HomeAttestationModes.Required && homeAttestation is null)
            {
                throw ServiceProblemException.Invalid("home-attestation", $"{destination} requires an attestation from your home country for this passport: ask for it in your profile first");
            }

            var sentAttestation = HomeAttestationModes.Uses(attestationMode) && homeAttestation is not null ? new HomeAttestationV1(homeAttestation.HomeCountry, homeAttestation.Attestation!) : null;
            if (sentAttestation is not null)
            {
                disclosed = [.. disclosed, "homeAttestation"];
            }

            if (identity?.EmployerRequired == true && employer is null)
            {
                throw ServiceProblemException.Invalid("employer", $"{destination} needs your employer or sponsoring organisation: add it to your profile first");
            }

            var sentEmployer = identity?.Employer == true ? employer : null;
            if (sentEmployer is not null)
            {
                disclosed = [.. disclosed, "employer"];
            }

            var applicant = new ApplicantData(personal.GivenNames, personal.Surname, personal.DateOfBirth, personal.Nationality, sentNames.Count == 0 ? null : sentNames, traveller.VettingBasis);

            var mapping = await SubjectForAsync(traveller.Id, destination, cancellationToken);
            var draft = DestinationDraft.Create(Guid.CreateVersion7(), submissionId, traveller.Id, carrying.Id, destination, product.ProductCode, product.Version, item.Expedited, JsonSerializer.Serialize(answers, Outbox.JsonOptions), now);
            draft.Status = DraftStatus.Submitting;
            draft.SealedAnswers = sealedAnswers;
            draft.Priority = item.Priority;
            draft.RenewsDraftId = renewing?.Id;
            draft.NextAction = "Waiting for the destination to acknowledge";
            await session.SaveAsync(draft, cancellationToken);

            // ADR-040: the documents this service asks for, sent to this destination only.
            var sentAttachments = await attachments.TakeForAsync(traveller, destination, product.ProductCode, product.Publication.Attachments, draft, renewing?.Id, cancellationToken);
            if (sentAttachments is not null)
            {
                disclosed = [.. disclosed, "attachments"];
            }

            var consent = ConsentRecord.Create(Guid.CreateVersion7(), traveller.Id, destination, draft.Id, MessagePurposes.ApplicationProcessing, string.Join(',', disclosed), now, ConsentNotices.SubmissionHomeVisibility);
            await session.SaveAsync(consent, cancellationToken);

            var package = new SubmissionPackageV1(draft.Id, submissionId, mapping.SubjectId, product.ProductCode, product.Version, item.Expedited, applicant, carryingData, evidence, answers, consent.Id, disclosed, disclosedFinancial, supportingData,
                item.Priority, sentAttestation, sentEmployer, renewing?.ApplicationNumber, sealedAnswers, sentAttachments);
            await session.EnqueueAsync(Deployments.Node(destination), MessageTypes.SubmissionPackage, MessagePurposes.ApplicationProcessing, draft.Id.ToString(), package, now, cancellationToken);
            await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "application.submitted", AuditOutcomes.Succeeded, destination, TargetType: nameof(DestinationDraft), TargetId: draft.Id.ToString(), Purpose: MessagePurposes.ApplicationProcessing, CorrelationId: draft.Id.ToString()), cancellationToken);
            drafts.Add(draft);
        }

        return drafts.Select(ToView).ToList();
    }

    public async Task<IReadOnlyList<DraftView>> ListAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        return (await vault.Session.Query<DestinationDraft>().Where(d => d.TravellerId == traveller.Id).OrderByDescending(d => d.CreatedAt).ToListAsync(cancellationToken))
            .Select(ToView).ToList();
    }

    public async Task RespondAsync(Guid accountId, Guid draftId, Guid requestId, string response, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(response) || response.Length > 4000)
        {
            throw ServiceProblemException.Invalid("response", "an answer of up to 4000 characters is required");
        }

        var draft = await OwnDraftAsync(accountId, draftId, cancellationToken);
        if (draft.Status != DraftStatus.InformationRequested)
        {
            throw ServiceProblemException.Conflict("no-request", "there is no open question on this application");
        }

        draft.NextAction = "Answer sent to the destination";
        draft.UpdatedAt = timeProvider.GetUtcNow();
        await vault.Session.EnqueueAsync(Deployments.Node(draft.Destination), MessageTypes.ApplicantResponse, MessagePurposes.ApplicationProcessing, draft.Id.ToString(), new ApplicantResponseV1(draft.Id, requestId, response.Trim()), timeProvider.GetUtcNow(), cancellationToken);
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(accountId.ToString(), "application.information-provided", AuditOutcomes.Succeeded, draft.Destination, TargetType: nameof(DestinationDraft), TargetId: draft.Id.ToString()), cancellationToken);
    }

    public async Task WithdrawAsync(Guid accountId, Guid draftId, CancellationToken cancellationToken)
    {
        var draft = await OwnDraftAsync(accountId, draftId, cancellationToken);
        if (draft.Status is DraftStatus.Granted or DraftStatus.Refused or DraftStatus.Withdrawn or DraftStatus.Revoked or DraftStatus.NotAccepted)
        {
            throw ServiceProblemException.Conflict("final", "this application is already decided");
        }

        draft.NextAction = "Withdrawal sent to the destination";
        draft.UpdatedAt = timeProvider.GetUtcNow();
        await vault.Session.EnqueueAsync(Deployments.Node(draft.Destination), MessageTypes.Withdraw, MessagePurposes.ApplicationProcessing, draft.Id.ToString(), new WithdrawV1(draft.Id, "withdrawn by the traveller"), timeProvider.GetUtcNow(), cancellationToken);
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(accountId.ToString(), "application.withdrawn", AuditOutcomes.Succeeded, draft.Destination, TargetType: nameof(DestinationDraft), TargetId: draft.Id.ToString()), cancellationToken);
    }

    /// <summary>The traveller asks a destination to reconsider a refusal (FR-APP-014). The node checks the window and eligibility.</summary>
    public async Task RequestReconsiderationAsync(Guid accountId, Guid draftId, string grounds, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(grounds) || grounds.Length > 4000)
        {
            throw ServiceProblemException.Invalid("grounds", "grounds of up to 4000 characters are required");
        }

        var draft = await OwnDraftAsync(accountId, draftId, cancellationToken);
        if (draft.Status != DraftStatus.Refused)
        {
            throw ServiceProblemException.Conflict("not-refused", "only a refused application can be reconsidered");
        }

        var now = timeProvider.GetUtcNow();
        draft.NextAction = "Reconsideration request sent to the destination";
        draft.UpdatedAt = now;
        await vault.Session.EnqueueAsync(Deployments.Node(draft.Destination), MessageTypes.ReconsiderationRequest, MessagePurposes.ApplicationProcessing, draft.Id.ToString(), new ReconsiderationRequestV1(draft.Id, grounds.Trim()), now, cancellationToken);
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(accountId.ToString(), "application.reconsideration-requested", AuditOutcomes.Succeeded, draft.Destination, TargetType: nameof(DestinationDraft), TargetId: draft.Id.ToString()), cancellationToken);
    }

    /// <summary>The traveller consents to disclose the new passport to the destination so it can re-link (SRS v1.2).</summary>
    public async Task RelinkAsync(Guid accountId, Guid draftId, CancellationToken cancellationToken)
    {
        var draft = await OwnDraftAsync(accountId, draftId, cancellationToken);
        if (draft.Status != DraftStatus.RequiresRelink)
        {
            throw ServiceProblemException.Conflict("not-relink", "this authorisation does not need re-linking");
        }

        var session = vault.Session;
        var document = await profiles.ActiveTravelDocumentAsync(draft.TravellerId, cancellationToken)
            ?? throw ServiceProblemException.Conflict("no-document", "add your new passport first");
        var evidence = await EvidenceForAsync(draft.TravellerId, document.Id, cancellationToken);
        if (!evidence.Any(e => e.Kind == nameof(EvidenceKind.DocumentAuthenticity)))
        {
            throw ServiceProblemException.Conflict("verify-first", "verify your new passport first");
        }

        var now = timeProvider.GetUtcNow();
        var mapping = await SubjectForAsync(draft.TravellerId, draft.Destination, cancellationToken);
        var consent = ConsentRecord.Create(Guid.CreateVersion7(), draft.TravellerId, draft.Destination, draft.Id, MessagePurposes.AuthorisationMaintenance, "document.type,document.issuingCountry,document.number,document.expiresOn,document.chipStatus,evidence.summary", now);
        await session.SaveAsync(consent, cancellationToken);
        draft.DocumentId = document.Id;
        draft.NextAction = "Re-link sent to the destination";
        draft.UpdatedAt = now;
        await session.EnqueueAsync(
            Deployments.Node(draft.Destination),
            MessageTypes.RelinkRequest,
            MessagePurposes.AuthorisationMaintenance,
            draft.Id.ToString(),
            new RelinkRequestV1(draft.Id, mapping.SubjectId, await DocumentDataAsync(document, cancellationToken), evidence, consent.Id),
            now,
            cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "authorisation.relink-requested", AuditOutcomes.Succeeded, draft.Destination, TargetType: nameof(DestinationDraft), TargetId: draft.Id.ToString(), Purpose: MessagePurposes.AuthorisationMaintenance), cancellationToken);
    }

    /// <summary>Applies a node's status message to the draft projection. Only the destination's own node may update it.</summary>
    public async Task ApplyStatusAsync(string sender, StatusChangedV1 status, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var draft = await session.GetAsync<DestinationDraft>(status.DraftId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (draft is null || Deployments.Node(draft.Destination) != sender)
        {
            throw new InvalidOperationException($"{sender} may not update draft {status.DraftId}.");
        }

        if (!Enum.TryParse<DraftStatus>(status.Status, out var newStatus))
        {
            throw new InvalidOperationException($"Unknown status '{status.Status}'.");
        }

        draft.Status = newStatus;
        draft.ApplicationNumber = string.IsNullOrEmpty(status.ApplicationNumber) ? draft.ApplicationNumber : status.ApplicationNumber;
        draft.NextAction = status.NextAction;
        draft.QuoteJson = status.Quote is null ? draft.QuoteJson : JsonSerializer.Serialize(status.Quote, Outbox.JsonOptions);
        draft.CheckoutUrl = newStatus == DraftStatus.PaymentRequired ? status.CheckoutUrl ?? draft.CheckoutUrl : null;
        // ADR-034: the destination's identity session link stays until the destination sends any other update.
        draft.IdentityCheckUrl = status.IdentityCheckUrl;
        draft.InformationRequest = status.InformationRequest is null ? null : JsonSerializer.Serialize(status.InformationRequest, Outbox.JsonOptions);
        draft.RespondBy = status.InformationRequest?.RespondBy;
        if (status.CredentialJws is not null)
        {
            draft.CredentialJws = status.CredentialJws;
        }

        if (status.WalletOffer is not null)
        {
            draft.WalletOffer = status.WalletOffer;
            draft.WalletTxCodeProtected = protector.ProtectOptional(status.WalletTxCode);
        }

        if (newStatus is DraftStatus.Revoked or DraftStatus.RequiresRelink)
        {
            draft.CredentialJws = null;
        }

        if (newStatus is DraftStatus.Revoked or DraftStatus.RequiresRelink or DraftStatus.Expired)
        {
            draft.WalletOffer = null;
            draft.WalletTxCodeProtected = null;
        }

        draft.ValidUntil = status.ValidUntil ?? draft.ValidUntil;
        draft.UpdatedAt = timeProvider.GetUtcNow();

        var traveller = await session.GetAsync<Traveller>(draft.TravellerId, cancellationToken);
        var (subject, body, _) = TravellerNotices.ForStatus(traveller.PreferredLanguage, status.Notices, draft.ApplicationNumber ?? draft.Destination, draft.Destination, newStatus.ToString(), status.NextAction);
        await session.EnqueueAsync(
            OutboxMessage.LocalRecipient,
            MessageTypes.NotifyTraveller,
            MessagePurposes.TravellerNotification,
            draft.Id.ToString(),
            new NotifyTravellerV1(traveller.AccountId, subject, body),
            timeProvider.GetUtcNow(),
            cancellationToken);
    }

    /// <summary>
    /// One-step renewal (ADR-028): a new application to the same destination and product, at its current
    /// version, with the earlier answers and the current profile. Not a extension: the destination decides again.
    /// </summary>
    public async Task<IReadOnlyList<DraftView>> RenewAsync(Guid accountId, Guid draftId, bool consentGiven, CancellationToken cancellationToken)
    {
        var draft = await OwnDraftAsync(accountId, draftId, cancellationToken);
        if (draft.Status is not (DraftStatus.Granted or DraftStatus.Expired))
        {
            throw ServiceProblemException.Conflict("not-renewable", "only a granted or expired authorisation can be renewed");
        }

        if (await vault.Session.Query<DestinationDraft>().AnyAsync(d => d.RenewsDraftId == draft.Id && d.Status != DraftStatus.NotAccepted && d.Status != DraftStatus.Withdrawn && d.Status != DraftStatus.Refused, cancellationToken))
        {
            throw ServiceProblemException.Conflict("renewal-open", "a renewal of this authorisation is already under way");
        }

        // ADR-037: sealed answers are sent again as they are; this service cannot read them.
        var answers = draft.SealedAnswers is null ? JsonSerializer.Deserialize<Dictionary<string, string>>(draft.AnswersJson, Outbox.JsonOptions) ?? [] : [];
        return await SubmitAsync(accountId, new SubmissionInput([new SubmissionItem(draft.Destination, draft.ProductCode, false, answers, draft.Priority, SealedAnswers: draft.SealedAnswers)], consentGiven), draft, cancellationToken);
    }

    /// <summary>
    /// Lost or replaced device (ADR-028): every destination holding an active authorisation cancels all wallet
    /// copies and sends a fresh offer. Returns the destinations asked.
    /// </summary>
    public async Task<IReadOnlyList<string>> ResetWalletAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var session = vault.Session;
        var drafts = await session.Query<DestinationDraft>().Where(d => d.TravellerId == traveller.Id && d.Status == DraftStatus.Granted).ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        foreach (var draft in drafts)
        {
            var mapping = await SubjectForAsync(traveller.Id, draft.Destination, cancellationToken);
            draft.WalletOffer = null;
            draft.WalletTxCodeProtected = null;
            draft.NextAction = "Wallet copies are being cancelled";
            draft.UpdatedAt = now;
            await session.EnqueueAsync(Deployments.Node(draft.Destination), MessageTypes.WalletReset, MessagePurposes.AuthorisationMaintenance, draft.Id.ToString(), new WalletResetV1(draft.Id, mapping.SubjectId, now), now, cancellationToken);
        }

        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "wallet.reset-requested", AuditOutcomes.Succeeded, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Reason: $"{drafts.Count} authorisation(s)", Purpose: MessagePurposes.AuthorisationMaintenance), cancellationToken);
        return drafts.Select(d => d.Destination).Distinct().ToList();
    }

    /// <summary>The combined card (ADR-028): every valid authorisation, each still signed by its own destination.</summary>
    public async Task<CombinedCard> CardAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var personal = profiles.ReadPersonal(traveller) ?? throw ServiceProblemException.Conflict("profile-incomplete", "complete your profile first");
        var document = await profiles.ActiveTravelDocumentAsync(traveller.Id, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var drafts = await vault.Session.Query<DestinationDraft>()
            .Where(d => d.TravellerId == traveller.Id && d.Status == DraftStatus.Granted && d.ValidUntil > now)
            .OrderBy(d => d.Destination)
            .ToListAsync(cancellationToken);
        var profilesByCountry = (await catalogue.CountryProfilesAsync(cancellationToken)).ToDictionary(p => p.Country);
        var destinations = new List<CardDestination>();
        foreach (var draft in drafts)
        {
            var publication = await catalogue.PublicationAsync(draft.Destination, draft.ProductCode, draft.ProductVersion, cancellationToken);
            var fastTrack = publication?.Benefits?.FastTrackLanes == true;
            destinations.Add(new CardDestination(draft.Destination, draft.ProductCode, draft.ApplicationNumber, draft.ValidUntil, fastTrack, fastTrack ? profilesByCountry.GetValueOrDefault(draft.Destination)?.FastTrackLanes : null, draft.CredentialJws));
        }

        var attestation = document is null ? null : await vault.Session.Query<HomeAttestationRecord>()
            .Where(r => r.TravellerId == traveller.Id && r.DocumentId == document.Id && r.Status == HomeAttestationRecordStatus.Issued && r.ExpiresAt > now)
            .OrderByDescending(r => r.ExpiresAt)
            .FirstOrDefaultAsync(cancellationToken);
        var number = document is null ? null : profiles.DecryptNumber(document);
        return new CombinedCard(
            personal.GivenNames,
            personal.Surname,
            personal.DateOfBirth,
            personal.Nationality,
            document?.IssuingCountry,
            number is null ? null : new string('*', Math.Max(0, number.Length - 3)) + number[^Math.Min(3, number.Length)..],
            document?.ExpiresOn,
            destinations,
            attestation?.HomeCountry,
            attestation?.ExpiresAt,
            now);
    }

    /// <summary>Reminds travellers once that an authorisation expires within the configured lead time (ADR-028). Returns the number sent.</summary>
    public async Task<int> SendExpiryRemindersAsync(CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var now = timeProvider.GetUtcNow();
        var horizon = now.AddDays(programme.ExpiryReminderDays);
        var due = await session.Query<DestinationDraft>()
            .Where(d => d.Status == DraftStatus.Granted && d.ExpiryReminderSentAt == null && d.ValidUntil != null && d.ValidUntil <= horizon && d.ValidUntil > now)
            .OrderBy(d => d.ValidUntil)
            .Take(200)
            .ToListAsync(cancellationToken);
        foreach (var draft in due)
        {
            var traveller = await session.GetAsync<Traveller>(draft.TravellerId, cancellationToken);
            draft.ExpiryReminderSentAt = now;
            var body = $"Your authorisation for {draft.Destination} ({draft.ApplicationNumber}) expires on {draft.ValidUntil:yyyy-MM-dd}. You can renew it in one step from your applications; {draft.Destination} decides the renewal again.";
            await session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.NotifyTraveller, MessagePurposes.TravellerNotification, draft.Id.ToString(), new NotifyTravellerV1(traveller.AccountId, "Your authorisation expires soon", body), now, cancellationToken);
        }

        return due.Count;
    }

    public EmployerV1? GetEmployer(Traveller traveller) => ReadEmployer(traveller);

    /// <summary>
    /// Sets or removes the traveller's employer (ADR-028). Destinations that received the earlier value with
    /// an application that is still open or granted are told, so they can review it. Returns those destinations.
    /// </summary>
    public async Task<IReadOnlyList<string>> UpdateEmployerAsync(Guid accountId, EmployerV1? employer, CancellationToken cancellationToken)
    {
        if (employer is not null)
        {
            employer = new EmployerV1(employer.Organisation?.Trim() ?? string.Empty, employer.Role?.Trim() ?? string.Empty, (employer.Country ?? string.Empty).Trim().ToUpperInvariant(), string.IsNullOrWhiteSpace(employer.RegistrationNumber) ? null : employer.RegistrationNumber.Trim());
            if (employer.Organisation.Length is < 1 or > 200 || employer.Role.Length is < 1 or > 100)
            {
                throw ServiceProblemException.Invalid("employer", "organisation (up to 200 characters) and role (up to 100) are required");
            }

            if (employer.Country.Length != 3 || !employer.Country.All(char.IsAsciiLetterUpper))
            {
                throw ServiceProblemException.Invalid("employer.country", "the organisation's country is an ICAO alpha-3 code, for example JAM");
            }

            if (employer.RegistrationNumber is { Length: > 64 })
            {
                throw ServiceProblemException.Invalid("employer.registrationNumber", "the registration number has up to 64 characters");
            }
        }

        var session = vault.Session;
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        traveller.EmployerProtected = employer is null ? null : protector.Protect(JsonSerializer.Serialize(employer, Outbox.JsonOptions));
        traveller.EmployerUpdatedAt = now;
        traveller.UpdatedAt = now;

        var live = new[] { DraftStatus.Submitting, DraftStatus.Submitted, DraftStatus.PaymentRequired, DraftStatus.InAssessment, DraftStatus.InformationRequested, DraftStatus.UnderReconsideration, DraftStatus.Granted, DraftStatus.RequiresRelink };
        var drafts = await session.Query<DestinationDraft>().Where(d => d.TravellerId == traveller.Id && live.Contains(d.Status)).ToListAsync(cancellationToken);
        var draftIds = drafts.Select(d => d.Id).ToList();
        var withEmployer = (await session.Query<ConsentRecord>().Where(c => draftIds.Contains(c.DraftId) && c.Purpose == MessagePurposes.ApplicationProcessing).ToListAsync(cancellationToken))
            .Where(c => c.DisclosedFields.Split(',').Contains("employer"))
            .Select(c => c.DraftId)
            .ToHashSet();
        var informed = new List<string>();
        foreach (var draft in drafts.Where(d => withEmployer.Contains(d.Id)))
        {
            var mapping = await SubjectForAsync(traveller.Id, draft.Destination, cancellationToken);
            var consent = ConsentRecord.Create(Guid.CreateVersion7(), traveller.Id, draft.Destination, draft.Id, MessagePurposes.AuthorisationMaintenance, "employer", now);
            await session.SaveAsync(consent, cancellationToken);
            await session.EnqueueAsync(Deployments.Node(draft.Destination), MessageTypes.EmployerChanged, MessagePurposes.AuthorisationMaintenance, draft.Id.ToString(), new EmployerChangedV1(draft.Id, mapping.SubjectId, employer, consent.Id, now), now, cancellationToken);
            informed.Add(draft.Destination);
        }

        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "profile.employer-changed", AuditOutcomes.Succeeded, TargetType: nameof(Traveller), TargetId: traveller.Id.ToString(), Reason: informed.Count == 0 ? "no destination holds it" : $"reported to {string.Join(", ", informed.Distinct())}"), cancellationToken);
        return informed.Distinct().ToList();
    }

    /// <summary>What a country receives about the traveller's current passport, under that country's subject id.</summary>
    public async Task<(string SubjectId, DocumentData Document, IReadOnlyList<EvidenceSummary> Evidence)> DisclosureForAsync(Guid travellerId, TravelDocument document, string country, CancellationToken cancellationToken)
    {
        var mapping = await SubjectForAsync(travellerId, country, cancellationToken);
        return (mapping.SubjectId, await DocumentDataAsync(document, cancellationToken), await EvidenceForAsync(travellerId, document.Id, cancellationToken));
    }

    /// <summary>
    /// The answers to send (ADR-037). Answers the app sealed are checked only for the destination's current key: the
    /// destination checks them on intake. Clear answers are checked here, then sealed when this country seals answers.
    /// </summary>
    private (Dictionary<string, string> Answers, string? Sealed) AnswersFor(string destination, string productCode, IReadOnlyList<QuestionDefinition> questions, IReadOnlyDictionary<string, IReadOnlyList<LookupOption>>? lookups, SubmissionItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.SealedAnswers))
        {
            if (item.Answers.Count > 0)
            {
                throw ServiceProblemException.Invalid("answers", $"{destination}: send the answers either sealed or in clear, not both");
            }

            if (item.SealedAnswers.Length > Vnti.Contracts.Credentials.SealedAnswers.MaxLength)
            {
                throw ServiceProblemException.Invalid("sealed-answers", $"{destination}: the sealed answers are too large");
            }

            var current = directory.AnswerKeyFor(destination)
                ?? throw ServiceProblemException.Invalid("sealed-answers", $"{destination} publishes no key for sealed answers");
            if (Vnti.Contracts.Credentials.SealedAnswers.KeyIdOf(item.SealedAnswers) != current.KeyId)
            {
                throw ServiceProblemException.Conflict("sealed-answers-key", $"{destination} has changed its key for sealed answers: enter your answers again");
            }

            return ([], item.SealedAnswers);
        }

        var missing = questions.Where(q => q.Required && (!item.Answers.TryGetValue(q.Id, out var a) || string.IsNullOrWhiteSpace(a))).Select(q => q.Label).ToList();
        if (missing.Count > 0)
        {
            throw ServiceProblemException.Invalid("answers", $"{destination}: missing {string.Join(", ", missing)}");
        }

        var answers = questions.Where(q => item.Answers.ContainsKey(q.Id)).ToDictionary(q => q.Id, q => item.Answers[q.Id].Trim());
        if (Lookup.InvalidChoice(questions, lookups, answers) is { } invalid)
        {
            throw ServiceProblemException.Invalid("answers", $"{destination}: choose one of the listed answers for {invalid}");
        }

        if (!settings.SealedAnswers)
        {
            return (answers, null);
        }

        // Sealed on receipt: the clear answers are never stored or queued here (ADR-037 decision 2, portal path).
        var key = directory.AnswerKeyFor(destination)
            ?? throw ServiceProblemException.Conflict("sealed-answers-unavailable", $"{destination} has not published a key for sealed answers yet, and this service sends answers sealed only");
        return ([], Vnti.Contracts.Credentials.SealedAnswers.Seal(productCode, answers, System.Text.Json.Nodes.JsonNode.Parse(key.Jwk)!.AsObject()));
    }

    private EmployerV1? ReadEmployer(Traveller traveller) =>
        traveller.EmployerProtected is null ? null : JsonSerializer.Deserialize<EmployerV1>(protector.Unprotect(traveller.EmployerProtected), Outbox.JsonOptions);

    private async Task<IReadOnlyList<EvidenceSummary>> EvidenceForAsync(Guid travellerId, Guid documentId, CancellationToken cancellationToken)
    {
        var records = await vault.Session.Query<EvidenceRecord>()
            .Where(e => e.TravellerId == travellerId && (e.DocumentId == documentId || e.DocumentId == null))
            .OrderByDescending(e => e.ObservedAt)
            .ToListAsync(cancellationToken);
        return records.GroupBy(e => e.Kind)
            .Select(g => g.First())
            .Where(e => e.Kind != EvidenceKind.Deduplication)
            .Select(e => new EvidenceSummary(e.Kind.ToString(), e.Outcome.ToString(), e.Confidence, e.Provider, e.ObservedAt, e.Modality, e.Method, e.Quality, e.ProcessingLocation, e.AssuranceLevel, e.VettingCountry, e.VettingBasis))
            .ToList();
    }

    /// <summary>Document data for a destination, with the chip evidence and trust material it needs to re-verify the chip itself.</summary>
    private async Task<DocumentData> DocumentDataAsync(TravelDocument document, CancellationToken cancellationToken)
    {
        ChipEvidenceV1? chip = null;
        if (document.ChipSod is not null)
        {
            var anchors = await trustStore.ActiveForAsync(document.IssuingCountry, cancellationToken);
            chip = new ChipEvidenceV1(document.ChipSod, profiles.DecryptChipDg1(document), anchors);
        }

        return new DocumentData(document.DocumentType, document.IssuingCountry, profiles.DecryptNumber(document), document.ExpiresOn, document.ChipStatus.ToString(), chip);
    }

    private Task<SubjectMapping> SubjectForAsync(Guid travellerId, string destination, CancellationToken cancellationToken) =>
        SubjectMappings.GetOrCreateAsync(vault.Session, travellerId, destination, cancellationToken);

    private async Task<DestinationDraft> OwnDraftAsync(Guid accountId, Guid draftId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var draft = await vault.Session.GetAsync<DestinationDraft>(draftId, cancellationToken);
        return draft is not null && draft.TravellerId == traveller.Id ? draft : throw ServiceProblemException.NotFound("application");
    }

    private static DraftView ToView(DestinationDraft d) => new(
        d.Id,
        d.SubmissionId,
        d.Destination,
        d.ProductCode,
        d.ProductVersion,
        d.Expedited,
        d.Status,
        d.ApplicationNumber,
        d.NextAction,
        d.QuoteJson is null ? null : JsonSerializer.Deserialize<FeeQuote>(d.QuoteJson, Outbox.JsonOptions),
        d.CheckoutUrl,
        d.InformationRequest is null ? null : JsonSerializer.Deserialize<InformationRequestView>(d.InformationRequest, Outbox.JsonOptions),
        d.CredentialJws,
        d.ValidUntil,
        d.CreatedAt,
        d.UpdatedAt,
        d.WalletOffer,
        d.Priority,
        d.RenewsDraftId,
        d.IdentityCheckUrl);
}
