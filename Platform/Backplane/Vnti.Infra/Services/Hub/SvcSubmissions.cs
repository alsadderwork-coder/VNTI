using System.Security.Cryptography;
using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Messaging;
using Vnti.Core.Domain.Travellers;
using Vnti.Core.Services;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Audit;
using Vnti.Infra.Messaging;
using Vnti.Infra.Persistence;
using Vnti.Infra.Security;

namespace Vnti.Infra.Services.Hub;

public sealed record SubmissionItem(string Destination, string ProductCode, bool Expedited, Dictionary<string, string> Answers);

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
    string? WalletOffer = null);

/// <summary>
/// Multi-destination submission (ADR-021, FR-APP-015): one submission becomes one independent
/// application per destination, each with its own consent, pseudonymous subject id and package.
/// The hub keeps a traveller-visible projection of each node's status.
/// </summary>
public sealed class SvcSubmissions(
    UnitOfWork vault,
    SvcAudit vaultAudit,
    SvcProfile profiles,
    SvcCatalogue catalogue,
    SvcTrustStore trustStore,
    SvcFinancialEvidence financialEvidence,
    FieldProtector protector,
    TimeProvider timeProvider)
{
    /// <summary>The fields every destination receives (FR-FED minimum disclosure for an application).</summary>
    public static readonly IReadOnlyList<string> DisclosedFields =
    [
        "givenNames", "surname", "dateOfBirth", "nationality", "document.type", "document.issuingCountry", "document.number", "document.expiresOn",
        "document.chipStatus", "evidence.summary", "answers",
    ];

    public const int MaxDestinationsPerSubmission = 10;

    public async Task<IReadOnlyList<DraftView>> SubmitAsync(Guid accountId, SubmissionInput input, CancellationToken cancellationToken)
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
        var submissionId = Guid.CreateVersion7();
        var drafts = new List<DestinationDraft>();

        foreach (var item in input.Items)
        {
            var destination = item.Destination.ToUpperInvariant();
            var product = await catalogue.FindCurrentAsync(destination, item.ProductCode, cancellationToken)
                ?? throw ServiceProblemException.Invalid("product", $"{destination} does not offer {item.ProductCode}");
            if (item.Expedited && !product.Publication.ExpediteAvailable)
            {
                throw ServiceProblemException.Invalid("expedite", $"{destination} does not offer expedited processing for {item.ProductCode}");
            }

            var missing = product.Publication.Questions.Where(q => q.Required && (!item.Answers.TryGetValue(q.Id, out var a) || string.IsNullOrWhiteSpace(a))).Select(q => q.Label).ToList();
            if (missing.Count > 0)
            {
                throw ServiceProblemException.Invalid("answers", $"{destination}: missing {string.Join(", ", missing)}");
            }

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

            var applicant = new ApplicantData(personal.GivenNames, personal.Surname, personal.DateOfBirth, personal.Nationality, sentNames.Count == 0 ? null : sentNames);

            var answers = product.Publication.Questions.Where(q => item.Answers.ContainsKey(q.Id)).ToDictionary(q => q.Id, q => item.Answers[q.Id].Trim());
            var mapping = await SubjectForAsync(traveller.Id, destination, cancellationToken);
            var draft = DestinationDraft.Create(Guid.CreateVersion7(), submissionId, traveller.Id, document.Id, destination, product.ProductCode, product.Version, item.Expedited, JsonSerializer.Serialize(answers, Outbox.JsonOptions), now);
            draft.Status = DraftStatus.Submitting;
            draft.NextAction = "Waiting for the destination to acknowledge";
            await session.SaveAsync(draft, cancellationToken);

            var consent = ConsentRecord.Create(Guid.CreateVersion7(), traveller.Id, destination, draft.Id, MessagePurposes.ApplicationProcessing, string.Join(',', disclosed), now);
            await session.SaveAsync(consent, cancellationToken);

            var package = new SubmissionPackageV1(draft.Id, submissionId, mapping.SubjectId, product.ProductCode, product.Version, item.Expedited, applicant, documentData, evidence, answers, consent.Id, disclosed, disclosedFinancial, supportingData);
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
        var draft = await session.GetAsync<DestinationDraft>(status.DraftId, NHibernate.LockMode.Upgrade, cancellationToken);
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

    private async Task<IReadOnlyList<EvidenceSummary>> EvidenceForAsync(Guid travellerId, Guid documentId, CancellationToken cancellationToken)
    {
        var records = await vault.Session.Query<EvidenceRecord>()
            .Where(e => e.TravellerId == travellerId && (e.DocumentId == documentId || e.DocumentId == null))
            .OrderByDescending(e => e.ObservedAt)
            .ToListAsync(cancellationToken);
        return records.GroupBy(e => e.Kind)
            .Select(g => g.First())
            .Where(e => e.Kind != EvidenceKind.Deduplication)
            .Select(e => new EvidenceSummary(e.Kind.ToString(), e.Outcome.ToString(), e.Confidence, e.Provider, e.ObservedAt, e.Modality, e.Method, e.Quality, e.ProcessingLocation, e.AssuranceLevel))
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
        d.WalletOffer);
}
