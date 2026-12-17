using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Applications;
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
/// <param name="Primary">ADR-049: for a citizen of a country that is not a member, the destination that decides first.</param>
public sealed record SubmissionItem(string Destination, string ProductCode, bool Expedited, Dictionary<string, string> Answers, bool Priority = false, string? TravelDocument = null, string? SealedAnswers = null, bool Primary = false);

/// <param name="HomeAnswers">ADR-049: answers to the questions of the home country's approval product, when it asks any.</param>
public sealed record SubmissionInput(IReadOnlyList<SubmissionItem> Items, bool ConsentGiven, Dictionary<string, string>? HomeAnswers = null);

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
    string? IdentityCheckUrl = null,
    DraftRole Role = DraftRole.Destination,
    bool Prepaid = false);

/// <param name="Kind">home: the home country approves first; primary: the traveller picks a primary country; none: no home approval is published, each country receives its application at once.</param>
public sealed record FirstApprovalPreview(string Kind, string? Country, string? ProductCode, string? ProductName, ProductPublication? Publication, string? PaymentMode, IReadOnlyDictionary<string, decimal>? ExchangeRates);

/// <summary>ADR-049: one submission as the traveller sees it, with its external status only.</summary>
public sealed record SubmissionView(Guid Id, FirstApprovalKind FirstApproval, string FirstApprover, string PaymentMode, SubmissionExternalStatus Status, DateTimeOffset? CompletedAt, DateTimeOffset? CardReleasedAt, DateTimeOffset CreatedAt, IReadOnlyList<DraftView> Applications);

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
    SvcCards cards,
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

        var financial = await financialEvidence.LatestAssertionsAsync(traveller.Id, cancellationToken);
        var names = await profiles.ReadNamesAsync(traveller.Id, cancellationToken);
        var employer = ReadEmployer(traveller);
        var homeAttestation = await LatestAttestationAsync(traveller.Id, document.Id, now, cancellationToken);

        // ADR-049 decision 1: who approves first. A citizen's own country, through its home approval product; for a
        // citizen of a country that is not a member, the destination they name as primary.
        var (firstApproval, approver, homeProduct, primary) = await FirstApproverAsync(traveller, personal.Nationality, input.Items, cancellationToken);
        var approverProfile = await catalogue.ProfileAsync(approver, cancellationToken);
        var paymentMode = approverProfile?.PaymentMode is { } mode && PaymentModes.IsKnown(mode) ? mode : PaymentModes.PerCountry;
        var submission = homeProduct is null && firstApproval == FirstApprovalKind.Home
            ? null
            : Submission.Create(Guid.CreateVersion7(), traveller.Id, firstApproval, approver, paymentMode, now);
        var submissionId = submission?.Id ?? Guid.CreateVersion7();
        if (submission is not null)
        {
            await session.SaveAsync(submission, cancellationToken);
        }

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
            if (travelType != Core.Services.Identity.DocumentTypes.Passport)
            {
                carrying = await profiles.ActiveDocumentOfTypeAsync(traveller.Id, travelType, cancellationToken)
                    ?? throw ServiceProblemException.Conflict("no-document", $"add your {travelType} document to your profile first");
                if (carrying.ExpiresOn <= DateOnly.FromDateTime(now.UtcDateTime))
                {
                    throw ServiceProblemException.Conflict("document-expired", $"your {travelType} document has expired");
                }
            }

            var (answers, sealedAnswers) = AnswersFor(destination, product.ProductCode, product.Publication.Questions, product.Publication.Lookups, item);
            var disclosed = await DisclosureForAsync(traveller.Id, destination, product.Publication, financial, names, homeAttestation, employer, cancellationToken);

            var draft = DestinationDraft.Create(Guid.CreateVersion7(), submissionId, traveller.Id, carrying.Id, destination, product.ProductCode, product.Version, item.Expedited, JsonSerializer.Serialize(answers, Outbox.JsonOptions), now);
            draft.SealedAnswers = sealedAnswers;
            draft.Priority = item.Priority;
            draft.RenewsDraftId = renewing?.Id;
            var isPrimary = primary is not null && ReferenceEquals(item, primary);
            draft.Role = isPrimary ? DraftRole.Primary : DraftRole.Destination;
            draft.Status = submission is null || isPrimary ? DraftStatus.Submitting : DraftStatus.WaitingForApproval;
            draft.NextAction = draft.Status == DraftStatus.WaitingForApproval
                ? firstApproval == FirstApprovalKind.Home ? $"Waiting for your home country ({approver}) to approve" : $"Waiting for {approver}, your first country, to decide"
                : "Waiting for the destination to acknowledge";
            await session.SaveAsync(draft, cancellationToken);

            // ADR-040: the documents this service asks for, sent to this destination only (ADR-049: one upload may serve several).
            var sentAttachments = await attachments.TakeForAsync(traveller, destination, product.ProductCode, product.Publication.Attachments, draft, renewing?.Id, cancellationToken);
            if (sentAttachments is not null)
            {
                disclosed = [.. disclosed, "attachments"];
            }

            var consent = ConsentRecord.Create(Guid.CreateVersion7(), traveller.Id, destination, draft.Id, MessagePurposes.ApplicationProcessing, string.Join(',', disclosed), now, ConsentNotices.SubmissionHomeVisibility);
            await session.SaveAsync(consent, cancellationToken);
            await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "application.submitted", AuditOutcomes.Succeeded, destination, TargetType: nameof(DestinationDraft), TargetId: draft.Id.ToString(), Purpose: MessagePurposes.ApplicationProcessing, CorrelationId: draft.Id.ToString()), cancellationToken);
            drafts.Add(draft);
        }

        await attachments.DropSharedAsync(traveller.Id, cancellationToken);
        if (submission is null)
        {
            // No home approval published by the traveller's own country: each destination receives its application at once.
            foreach (var draft in drafts)
            {
                await SendAsync(traveller, draft, null, null, cancellationToken);
            }

            return drafts.Select(d => ToView(d, null)).ToList();
        }

        DestinationDraft gate;
        if (homeProduct is not null)
        {
            var (homeAnswers, homeSealed) = AnswersFor(approver, homeProduct.ProductCode, homeProduct.Publication.Questions, homeProduct.Publication.Lookups, new SubmissionItem(approver, homeProduct.ProductCode, false, input.HomeAnswers ?? []));
            gate = DestinationDraft.Create(Guid.CreateVersion7(), submissionId, traveller.Id, document.Id, approver, homeProduct.ProductCode, homeProduct.Version, false, JsonSerializer.Serialize(homeAnswers, Outbox.JsonOptions), now);
            gate.SealedAnswers = homeSealed;
            gate.Role = DraftRole.HomeApproval;
            gate.Status = DraftStatus.Submitting;
            gate.NextAction = "Waiting for your home country to acknowledge";
            await session.SaveAsync(gate, cancellationToken);
            var consent = ConsentRecord.Create(Guid.CreateVersion7(), traveller.Id, approver, gate.Id, MessagePurposes.ApplicationProcessing, string.Join(',', DisclosedFields.Append("destinations")), now, ConsentNotices.SubmissionHomeVisibility);
            await session.SaveAsync(consent, cancellationToken);
            await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "application.home-approval-requested", AuditOutcomes.Succeeded, approver, TargetType: nameof(DestinationDraft), TargetId: gate.Id.ToString(), Purpose: MessagePurposes.ApplicationProcessing, CorrelationId: gate.Id.ToString()), cancellationToken);
        }
        else
        {
            gate = drafts.Single(d => d.Role == DraftRole.Primary);
        }

        submission.FirstApprovalDraftId = gate.Id;
        var waiting = drafts.Where(d => d.Id != gate.Id).ToList();

        // ADR-049 decision 4: with one payment, the first approver collects each waiting destination's fee, converted at its own rates.
        var collect = new List<CollectV1>();
        if (paymentMode == PaymentModes.OnePayment && waiting.Count > 0)
        {
            var gateCurrency = (await catalogue.PublicationAsync(gate.Destination, gate.ProductCode, gate.ProductVersion, cancellationToken))?.Currency;
            foreach (var draft in waiting)
            {
                var publication = await catalogue.PublicationAsync(draft.Destination, draft.ProductCode, draft.ProductVersion, cancellationToken);
                var quote = publication is null ? null : FeeCalculator.Quote(publication, draft.Expedited, personal.Nationality);
                if (quote is null || quote.Total <= 0)
                {
                    continue;
                }

                if (gateCurrency is null || FeeCalculator.Convert(quote, gateCurrency, approverProfile?.ExchangeRates) is not { } charged)
                {
                    draft.NextAction = $"{draft.NextAction}. {draft.Destination}'s fee is paid separately: {approver} has no exchange rate for {quote.Currency}";
                    continue;
                }

                collect.Add(new CollectV1(draft.Id, draft.Destination, draft.ProductCode, quote, charged.Total, charged.Currency));
                draft.PrepaidJson = JsonSerializer.Serialize(new PrepaidV1(approver, string.Empty, quote.Total, quote.Currency), Outbox.JsonOptions);
            }
        }

        var first = new FirstApprovalV1(firstApproval == FirstApprovalKind.Home ? "home" : "primary", waiting.Select(d => new WaitingDestinationV1(d.Destination, d.ProductCode)).ToList(), collect.Count == 0 ? null : collect);
        await SendAsync(traveller, gate, first, null, cancellationToken);
        var all = homeProduct is null ? drafts : [gate, .. drafts];
        Refresh(submission, all);
        return all.Select(d => ToView(d, submission)).ToList();
    }

    /// <summary>
    /// ADR-049: what the apply page shows before submission: whether the traveller's home country approves first (and
    /// what its home approval asks), or that they pick a primary country; and how the home country is paid.
    /// </summary>
    public async Task<FirstApprovalPreview> FirstApprovalPreviewAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var personal = profiles.ReadPersonal(traveller);
        var national = traveller.VettingBasis == VettingBases.Home || (traveller.VettingBasis is null && personal is not null && string.Equals(personal.Nationality, settings.NationalityCode, StringComparison.Ordinal));
        if (!national)
        {
            return new FirstApprovalPreview("primary", null, null, null, null, null, null);
        }

        var product = await catalogue.HomeApprovalProductAsync(settings.Country, cancellationToken);
        if (product is null)
        {
            return new FirstApprovalPreview("none", settings.Country, null, null, null, null, null);
        }

        var profile = await catalogue.ProfileAsync(settings.Country, cancellationToken);
        return new FirstApprovalPreview("home", settings.Country, product.ProductCode, product.Name, product.Publication, profile?.PaymentMode ?? PaymentModes.PerCountry, profile?.ExchangeRates);
    }

    /// <summary>
    /// ADR-049 decision 1: the first approver. A national of this home service's country goes to its home approval
    /// product (none published: no home stage, as before ADR-049). Anyone else names a primary destination that
    /// accepts citizens of non-members; the first destination when none is named.
    /// </summary>
    private async Task<(FirstApprovalKind Kind, string Approver, CatalogueItem? HomeProduct, SubmissionItem? Primary)> FirstApproverAsync(Traveller traveller, string nationality, IReadOnlyList<SubmissionItem> items, CancellationToken cancellationToken)
    {
        var national = traveller.VettingBasis == VettingBases.Home || (traveller.VettingBasis is null && string.Equals(nationality, settings.NationalityCode, StringComparison.Ordinal));
        if (national)
        {
            if (items.Any(i => i.Primary))
            {
                throw ServiceProblemException.Invalid("primary", "your home country approves first; a primary country is only for citizens of countries that are not members");
            }

            return (FirstApprovalKind.Home, settings.Country, await catalogue.HomeApprovalProductAsync(settings.Country, cancellationToken), null);
        }

        var named = items.Where(i => i.Primary).ToList();
        if (named.Count > 1)
        {
            throw ServiceProblemException.Invalid("primary", "name one primary country");
        }

        var primary = named.Count == 1 ? named[0] : items[0];
        var country = primary.Destination.ToUpperInvariant();
        if (await catalogue.ProfileAsync(country, cancellationToken) is { AcceptsNonMemberNationals: false })
        {
            throw ServiceProblemException.Invalid("primary", $"{country} does not decide first for citizens of countries that are not members: choose another primary country");
        }

        return (FirstApprovalKind.Primary, country, null, primary);
    }

    /// <summary>The fields a destination receives (and the consent records), from what its product asks for. Throws when the profile lacks something required.</summary>
    private async Task<List<string>> DisclosureForAsync(Guid travellerId, string destination, ProductPublication publication, FinancialAssertionsV1? financial, IReadOnlyList<NameView> names, HomeAttestationRecord? homeAttestation, EmployerV1? employer, CancellationToken cancellationToken)
    {
        // FR-FIN-002, 015: a product may require financial evidence; it receives only its authorised assertion groups.
        if (publication.FinancialEvidence == FinancialEvidenceModes.Required && financial is null)
        {
            throw ServiceProblemException.Invalid("financial", $"{destination} requires financial evidence: upload a bank statement or connect your bank first");
        }

        var financialGroups = FinancialGroups(publication);
        var disclosed = financial is not null && financialGroups.Count > 0 ? [.. DisclosedFields, .. financialGroups.Select(g => $"financial.{g}")] : DisclosedFields.ToList();

        // FR-ID-005, FR-ID-006: name variants and supporting documents go only where the product asks for them.
        var identity = publication.Identity;
        var scripts = identity?.NameScripts ?? [];
        var missingScripts = scripts.Where(sc => !names.Any(n => n.Script == sc)).ToList();
        if (identity?.NameScriptsRequired == true && missingScripts.Count > 0)
        {
            throw ServiceProblemException.Invalid("names", $"{destination} needs your name in {string.Join(", ", missingScripts)} script: add it to your profile first");
        }

        var supportingTypes = identity?.SupportingDocuments ?? [];
        var supporting = await profiles.ActiveSupportingDocumentsAsync(travellerId, supportingTypes, cancellationToken);
        var missingTypes = supportingTypes.Where(t => !supporting.Any(d => d.DocumentType == t)).ToList();
        if (identity?.SupportingDocumentsRequired == true && missingTypes.Count > 0)
        {
            throw ServiceProblemException.Invalid("documents", $"{destination} needs these documents on your profile: {string.Join(", ", missingTypes)}");
        }

        if (names.Any(n => scripts.Contains(n.Script)))
        {
            disclosed.Add("applicant.names");
        }

        if (supporting.Count > 0)
        {
            disclosed.Add("documents.supporting");
        }

        // ADR-028: a home-country attestation and the employer go only where the product asks for them.
        if (publication.HomeAttestation == HomeAttestationModes.Required && homeAttestation is null)
        {
            throw ServiceProblemException.Invalid("home-attestation", $"{destination} requires an attestation from your home country for this passport: ask for it in your profile first");
        }

        if (HomeAttestationModes.Uses(publication.HomeAttestation) && homeAttestation is not null)
        {
            disclosed.Add("homeAttestation");
        }

        if (identity?.EmployerRequired == true && employer is null)
        {
            throw ServiceProblemException.Invalid("employer", $"{destination} needs your employer or sponsoring organisation: add it to your profile first");
        }

        if (identity?.Employer == true && employer is not null)
        {
            disclosed.Add("employer");
        }

        return disclosed;
    }

    private static IReadOnlyList<string> FinancialGroups(ProductPublication publication) =>
        publication.FinancialEvidence is FinancialEvidenceModes.Optional or FinancialEvidenceModes.Required ? publication.FinancialAssertions ?? [] : [];

    /// <summary>
    /// Builds and queues the package of one application from what the traveller consented to at submission (ADR-021),
    /// with the profile as it is now. Used at submission and when a first approval lets a waiting application go (ADR-049).
    /// </summary>
    private async Task SendAsync(Traveller traveller, DestinationDraft draft, FirstApprovalV1? firstApproval, PrepaidV1? prepaid, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var now = timeProvider.GetUtcNow();
        var personal = profiles.ReadPersonal(traveller)!;
        var passport = await profiles.ActiveTravelDocumentAsync(traveller.Id, cancellationToken);
        var carrying = await session.GetAsync<TravelDocument>(draft.DocumentId, cancellationToken);
        if (carrying is null || carrying.Status != DocumentStatus.Active)
        {
            carrying = passport ?? throw ServiceProblemException.Conflict("no-document", "add a valid passport first");
            draft.DocumentId = carrying.Id;
        }

        var consent = await session.Query<ConsentRecord>()
            .Where(c => c.DraftId == draft.Id && c.Purpose == MessagePurposes.ApplicationProcessing)
            .OrderByDescending(c => c.GrantedAt)
            .FirstAsync(cancellationToken);
        var disclosed = consent.DisclosedFields.Split(',', StringSplitOptions.RemoveEmptyEntries).Where(f => f != "destinations").ToList();
        var publication = await catalogue.PublicationAsync(draft.Destination, draft.ProductCode, draft.ProductVersion, cancellationToken);

        FinancialAssertionsV1? financial = null;
        var groups = disclosed.Where(f => f.StartsWith("financial.", StringComparison.Ordinal)).Select(f => f["financial.".Length..]).ToList();
        if (groups.Count > 0)
        {
            financial = (await financialEvidence.LatestAssertionsAsync(traveller.Id, cancellationToken))?.Restrict(groups);
        }

        List<NameVariantV1>? sentNames = null;
        if (disclosed.Contains("applicant.names"))
        {
            var scripts = publication?.Identity?.NameScripts ?? [];
            sentNames = (await profiles.ReadNamesAsync(traveller.Id, cancellationToken)).Where(n => scripts.Contains(n.Script)).Select(n => new NameVariantV1(n.Script, n.Purpose, n.GivenNames, n.Surname, n.TransliterationScheme)).ToList();
        }

        List<DocumentData>? supportingData = null;
        if (disclosed.Contains("documents.supporting"))
        {
            var supporting = await profiles.ActiveSupportingDocumentsAsync(traveller.Id, publication?.Identity?.SupportingDocuments ?? [], cancellationToken);
            supportingData = supporting.Count == 0 ? null : supporting.Select(d => new DocumentData(d.DocumentType, d.IssuingCountry, profiles.DecryptNumber(d), d.ExpiresOn, d.ChipStatus.ToString())).ToList();
        }

        HomeAttestationV1? attestation = null;
        if (disclosed.Contains("homeAttestation") && passport is not null && await LatestAttestationAsync(traveller.Id, passport.Id, now, cancellationToken) is { } record)
        {
            attestation = new HomeAttestationV1(record.HomeCountry, record.Attestation!);
        }

        var employer = disclosed.Contains("employer") ? ReadEmployer(traveller) : null;
        var sentAttachments = disclosed.Contains("attachments") ? await attachments.SentWithAsync(draft.Id, cancellationToken) : null;
        var answers = draft.SealedAnswers is null ? JsonSerializer.Deserialize<Dictionary<string, string>>(draft.AnswersJson, Outbox.JsonOptions) ?? [] : [];
        var renews = draft.RenewsDraftId is { } renewed ? (await session.GetAsync<DestinationDraft>(renewed, cancellationToken))?.ApplicationNumber : null;
        var evidence = await EvidenceForAsync(traveller.Id, passport?.Id ?? carrying.Id, cancellationToken);
        var applicant = new ApplicantData(personal.GivenNames, personal.Surname, personal.DateOfBirth, personal.Nationality, sentNames is { Count: > 0 } ? sentNames : null, traveller.VettingBasis);
        var mapping = await SubjectForAsync(traveller.Id, draft.Destination, cancellationToken);
        var package = new SubmissionPackageV1(draft.Id, draft.SubmissionId, mapping.SubjectId, draft.ProductCode, draft.ProductVersion, draft.Expedited, applicant, await DocumentDataAsync(carrying, cancellationToken), evidence, answers, consent.Id, disclosed, financial, supportingData,
            draft.Priority, attestation, employer, renews, draft.SealedAnswers, sentAttachments, firstApproval, prepaid);
        draft.Status = DraftStatus.Submitting;
        draft.UpdatedAt = now;
        await session.EnqueueAsync(Deployments.Node(draft.Destination), MessageTypes.SubmissionPackage, MessagePurposes.ApplicationProcessing, draft.Id.ToString(), package, now, cancellationToken);
    }

    private Task<HomeAttestationRecord?> LatestAttestationAsync(Guid travellerId, Guid documentId, DateTimeOffset now, CancellationToken cancellationToken) =>
        vault.Session.Query<HomeAttestationRecord>()
            .Where(r => r.TravellerId == travellerId && r.DocumentId == documentId && r.Status == HomeAttestationRecordStatus.Issued && r.ExpiresAt > now)
            .OrderByDescending(r => r.ExpiresAt)
            .FirstOrDefaultAsync(cancellationToken)!;

    public async Task<IReadOnlyList<DraftView>> ListAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var drafts = await vault.Session.Query<DestinationDraft>().Where(d => d.TravellerId == traveller.Id).OrderByDescending(d => d.CreatedAt).ToListAsync(cancellationToken);
        var submissions = (await vault.Session.Query<Submission>().Where(s => s.TravellerId == traveller.Id).ToListAsync(cancellationToken)).ToDictionary(s => s.Id);
        return drafts.Select(d => ToView(d, submissions.GetValueOrDefault(d.SubmissionId))).ToList();
    }

    /// <summary>ADR-049: the traveller's submissions, each with its external status and its applications.</summary>
    public async Task<IReadOnlyList<SubmissionView>> SubmissionsAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var submissions = await vault.Session.Query<Submission>().Where(s => s.TravellerId == traveller.Id).OrderByDescending(s => s.CreatedAt).Take(100).ToListAsync(cancellationToken);
        var ids = submissions.Select(s => s.Id).ToList();
        var drafts = (await vault.Session.Query<DestinationDraft>().Where(d => ids.Contains(d.SubmissionId)).ToListAsync(cancellationToken)).ToLookup(d => d.SubmissionId);
        return submissions.Select(s => new SubmissionView(s.Id, s.FirstApproval, s.FirstApprover, s.PaymentMode, s.ExternalStatus, s.CompletedAt, s.CardReleasedAt, s.CreatedAt,
            drafts[s.Id].OrderBy(d => d.Role == DraftRole.Destination ? 1 : 0).ThenBy(d => d.Destination, StringComparer.Ordinal).Select(d => ToView(d, s)).ToList())).ToList();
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
        if (draft.Status is DraftStatus.Granted or DraftStatus.Refused or DraftStatus.Withdrawn or DraftStatus.Revoked or DraftStatus.NotAccepted or DraftStatus.NotForwarded)
        {
            throw ServiceProblemException.Conflict("final", "this application is already decided");
        }

        if (draft.Status == DraftStatus.WaitingForApproval)
        {
            // ADR-049: never sent, so nothing to tell the destination. The first approver refunds its collected share when it is forwarded.
            var now = timeProvider.GetUtcNow();
            draft.Status = DraftStatus.Withdrawn;
            draft.NextAction = "Withdrawn before it was sent";
            draft.PrepaidJson = null;
            draft.UpdatedAt = now;
            await vaultAudit.AppendAsync(vault.Session, new AuditEntry(accountId.ToString(), "application.withdrawn", AuditOutcomes.Succeeded, draft.Destination, TargetType: nameof(DestinationDraft), TargetId: draft.Id.ToString(), Reason: "before forwarding"), cancellationToken);
            await RefreshAsync(draft.SubmissionId, cancellationToken);
            return;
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

        await AdvanceAsync(traveller, draft, cancellationToken);
    }

    /// <summary>
    /// ADR-049: moves the submission on after a status from one of its countries. When the first approver approves,
    /// the waiting applications go to their destinations (with the share it collected); when it refuses, they are not
    /// sent. When every destination has decided, the card is released.
    /// </summary>
    private async Task AdvanceAsync(Traveller traveller, DestinationDraft draft, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var submission = await session.GetAsync<Submission>(draft.SubmissionId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (submission is null)
        {
            return;
        }

        var drafts = await session.Query<DestinationDraft>().Where(d => d.SubmissionId == submission.Id).ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (draft.Id == submission.FirstApprovalDraftId)
        {
            var waiting = drafts.Where(d => d.Status == DraftStatus.WaitingForApproval).ToList();
            if (draft.Status == DraftStatus.Granted)
            {
                // A first approver that refused and then granted on reconsideration sends the ones it held back too.
                // Their share was refunded when it refused (ADR-049), so each destination asks for its own payment.
                foreach (var next in drafts.Where(d => d.Status == DraftStatus.NotForwarded))
                {
                    next.PrepaidJson = null;
                    await SendAsync(traveller, next, null, null, cancellationToken);
                    next.NextAction = $"Approved by {submission.FirstApprover} on reconsideration; sent to the destination";
                }

                foreach (var next in waiting)
                {
                    var prepaid = next.PrepaidJson is null ? null : JsonSerializer.Deserialize<PrepaidV1>(next.PrepaidJson, Outbox.JsonOptions)! with { Reference = draft.ApplicationNumber ?? draft.Id.ToString() };
                    next.PrepaidJson = prepaid is null ? null : JsonSerializer.Serialize(prepaid, Outbox.JsonOptions);
                    await SendAsync(traveller, next, null, prepaid, cancellationToken);
                    next.NextAction = submission.FirstApproval == FirstApprovalKind.Home ? "Approved by your home country; sent to the destination" : $"Approved by {submission.FirstApprover}; sent to the destination";
                }
            }
            else if (SubmissionStatusRules.StopsForwarding(draft.Status) && waiting.Count > 0)
            {
                foreach (var next in waiting)
                {
                    next.Status = DraftStatus.NotForwarded;
                    next.PrepaidJson = null;
                    next.NextAction = submission.FirstApproval == FirstApprovalKind.Home ? "Not sent: your home country did not approve the application" : $"Not sent: {submission.FirstApprover} did not approve the application";
                    next.UpdatedAt = now;
                }

                await session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.NotifyTraveller, MessagePurposes.TravellerNotification, submission.Id.ToString(),
                    new NotifyTravellerV1(traveller.AccountId, "Your other applications were not sent", $"{submission.FirstApprover} did not approve your application, so {string.Join(", ", waiting.Select(w => w.Destination))} did not receive it."), now, cancellationToken);
            }
        }

        var wasCompleted = submission.InternalStatus == SubmissionInternalStatus.Completed;
        Refresh(submission, drafts);
        if (!wasCompleted && submission.InternalStatus == SubmissionInternalStatus.Completed && submission.CardReleasedAt is null)
        {
            var own = await catalogue.ProfileAsync(settings.Country, cancellationToken);
            await cards.ReleaseAsync(submission, drafts, print: own?.CardIssue != CardIssueModes.OnRequest, cancellationToken);
        }
    }

    private async Task RefreshAsync(Guid submissionId, CancellationToken cancellationToken)
    {
        var submission = await vault.Session.GetAsync<Submission>(submissionId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (submission is not null)
        {
            var drafts = await vault.Session.Query<DestinationDraft>().Where(d => d.SubmissionId == submissionId).ToListAsync(cancellationToken);
            var wasCompleted = submission.InternalStatus == SubmissionInternalStatus.Completed;
            Refresh(submission, drafts);
            if (!wasCompleted && submission.InternalStatus == SubmissionInternalStatus.Completed && submission.CardReleasedAt is null)
            {
                var own = await catalogue.ProfileAsync(settings.Country, cancellationToken);
                await cards.ReleaseAsync(submission, drafts, print: own?.CardIssue != CardIssueModes.OnRequest, cancellationToken);
            }
        }
    }

    private void Refresh(Submission submission, IReadOnlyList<DestinationDraft> drafts)
    {
        var (internalStatus, externalStatus) = SubmissionStatusRules.Compute(drafts.Select(d => new SubmissionPart(d.Role, d.Status, d.Id == submission.FirstApprovalDraftId, d.IdentityCheckUrl is not null)).ToList());
        var now = timeProvider.GetUtcNow();
        if (internalStatus != submission.InternalStatus || externalStatus != submission.ExternalStatus)
        {
            submission.InternalStatus = internalStatus;
            submission.ExternalStatus = externalStatus;
            submission.UpdatedAt = now;
        }

        if (internalStatus is SubmissionInternalStatus.Completed or SubmissionInternalStatus.FirstApprovalRefused or SubmissionInternalStatus.Withdrawn)
        {
            submission.CompletedAt ??= now;
        }
    }

    /// <summary>
    /// One-step renewal (ADR-028): a new application to the same destination and product, at its current
    /// version, with the earlier answers and the current profile. Not a extension: the destination decides again.
    /// </summary>
    public async Task<IReadOnlyList<DraftView>> RenewAsync(Guid accountId, Guid draftId, bool consentGiven, CancellationToken cancellationToken)
    {
        var draft = await OwnDraftAsync(accountId, draftId, cancellationToken);
        if (draft.Status is not (DraftStatus.Granted or DraftStatus.Expired) || draft.Role == DraftRole.HomeApproval)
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
        var held = await SvcCards.HeldSubmissionsAsync(vault.Session, traveller.Id, cancellationToken);
        var drafts = (await vault.Session.Query<DestinationDraft>()
            .Where(d => d.TravellerId == traveller.Id && d.Status == DraftStatus.Granted && d.ValidUntil > now)
            .OrderBy(d => d.Destination)
            .ToListAsync(cancellationToken))
            .Where(d => !held.Contains(d.SubmissionId))
            .ToList();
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

    /// <summary>ADR-049 decision 8: in a submission, the wallet offer shows once every country has decided.</summary>
    private static DraftView ToView(DestinationDraft d, Submission? submission) => new(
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
        submission is null || submission.CardReleasedAt is not null ? d.WalletOffer : null,
        d.Priority,
        d.RenewsDraftId,
        d.IdentityCheckUrl,
        d.Role,
        d.PrepaidJson is not null);
}
