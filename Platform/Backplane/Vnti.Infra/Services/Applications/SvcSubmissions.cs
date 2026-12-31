using Vnti.Core.Services.Identity;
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
public sealed record SubmissionInput(IReadOnlyList<SubmissionItem> Items, bool ConsentGiven, Dictionary<string, string>? HomeAnswers = null, int? TermsVersion = null);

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
    bool Prepaid = false,
    string? DecisionReason = null,
    LocalText? DecisionReasonLabel = null,
    string? DecisionNote = null,
    IReadOnlyDictionary<string, string>? Answers = null,
    InformationAnswerView? InformationAnswer = null,
    DateOnly? SuspendedUntil = null,
    DateTimeOffset? ReinstatedAt = null);

/// <summary>ADR-092: the question the traveller answered last and what they sent, to read back; they cannot change it.</summary>
public sealed record InformationAnswerView(Guid RequestId, string Question, string? Response, IReadOnlyList<AnsweredField> Answers, IReadOnlyList<string> Files, DateTimeOffset SentAt);

public sealed record AnsweredField(string Label, string Value);

/// <param name="Kind">home: the home country approves first; primary: the traveller picks a primary country; none: no home approval is published, each country receives its application at once.</param>
/// <param name="NeedsInPersonCheck">
/// ADR-061 decision 7: member countries that do not take this traveller's application until a member's border has
/// confirmed them in person (the traveller sees the reason, never the internal label).
/// </param>
public sealed record FirstApprovalPreview(string Kind, string? Country, string? ProductCode, string? ProductName, ProductPublication? Publication,
    IReadOnlyList<string>? NeedsInPersonCheck = null);

/// <summary>ADR-049: one submission as the traveller sees it, with its external status only.</summary>
/// <param name="Open">ADR-051 decision 2: the traveller's one open application, to which countries can be added.</param>
/// <param name="ApprovedUntil">ADR-051 decision 5: the first approval's validity, never past the expiry of the document it was given for.</param>
public sealed record SubmissionView(Guid Id, FirstApprovalKind FirstApproval, string FirstApprover, string PaymentMode, SubmissionExternalStatus Status, DateTimeOffset? CompletedAt, DateTimeOffset? CardReleasedAt, DateTimeOffset CreatedAt, IReadOnlyList<DraftView> Applications, bool Open = false, DateTimeOffset? ApprovedUntil = null,
    SubmissionMainStatus Main = SubmissionMainStatus.InProgress, SubmissionSubStatus SubStatus = SubmissionSubStatus.UnderReview);

/// <param name="Applied">ADR-063: the traveller has sent an application, so the pages after the guided flow open.</param>
public sealed record TravellerSessionView(Guid Id, string Email, string DisplayName, bool Applied);

/// <summary>One valid destination on the combined card (ADR-028): each signed by its own destination.</summary>
public sealed record CardDestination(string Destination, string ProductCode, string? AuthorisationReference, DateTimeOffset? ValidUntil, bool FastTrack, string? FastTrackLanes, string? CredentialJws);

/// <summary>
/// The combined card (ADR-028 decision 2): a view built from separately signed authorisations, not a credential.
/// Verifiers check each destination's own credential.
/// </summary>
public sealed record CombinedCard(string GivenNames, string Surname, DateOnly DateOfBirth, string Nationality, string? DocumentIssuingCountry, string? DocumentNumberMasked, DateOnly? DocumentExpiresOn, IReadOnlyList<CardDestination> Destinations, DateTimeOffset GeneratedAt, CardView? Card = null);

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
    SvcFacePhotos photos,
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
        "document.chipStatus", "evidence.summary", "answers", FacePhotos.DisclosedField,
    ];

    // ADR-074 ticks every member country; the platform has 19 today.
    public const int MaxDestinationsPerSubmission = 50;

    public Task<IReadOnlyList<DraftView>> SubmitAsync(Guid accountId, SubmissionInput input, CancellationToken cancellationToken) =>
        SubmitAsync(accountId, input, renewing: null, cancellationToken);

    /// <summary>What every new line of an application is built from: the profile as it is now.</summary>
    private sealed record ApplyContext(Traveller Traveller, PersonalDetails Personal, TravelDocument Document, FinancialAssertionsV1? Financial, IReadOnlyList<NameView> Names, EmployerV1? Employer, ContactDetailsV1? Contact, DateTimeOffset Now, int TermsVersion);

    private async Task<ApplyContext> ContextAsync(Guid accountId, bool consentGiven, int? termsVersion, CancellationToken cancellationToken)
    {
        if (!consentGiven)
        {
            throw ServiceProblemException.Invalid("consent", "consent to disclose your data to each destination is required");
        }

        // ADR-098: the traveller agreed to the text the page showed. A new one published meanwhile has to be read first.
        var terms = await catalogue.TermsVersionAsync(cancellationToken);
        if (termsVersion is { } seen && seen != terms)
        {
            throw ServiceProblemException.Conflict("terms-changed", "the terms have changed; open them again and agree to the new text");
        }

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
        return new ApplyContext(traveller, personal, document, financial, names, ReadEmployer(traveller), profiles.ReadContact(traveller), now, terms);
    }

    /// <summary>ADR-086: refuses a new application or a renewal without an identity check made for it.</summary>
    private static void RequireIdentityCheck(bool due)
    {
        if (due)
        {
            throw ServiceProblemException.Conflict("identity-check-due", "check your identity again first: a new application and a renewal need a new reading of your passport and a new selfie");
        }
    }

    private static void CheckItems(IReadOnlyList<SubmissionItem>? items)
    {
        if (items is not { Count: > 0 and <= MaxDestinationsPerSubmission })
        {
            throw ServiceProblemException.Invalid("items", $"choose 1 to {MaxDestinationsPerSubmission} destinations");
        }

        if (items.Select(i => i.Destination.ToUpperInvariant()).Distinct().Count() != items.Count)
        {
            throw ServiceProblemException.Invalid("items", "one application per destination in a submission");
        }
    }

    private async Task<IReadOnlyList<DraftView>> SubmitAsync(Guid accountId, SubmissionInput input, DestinationDraft? renewing, CancellationToken cancellationToken)
    {
        CheckItems(input.Items);
        var context = await ContextAsync(accountId, input.ConsentGiven, input.TermsVersion, cancellationToken);
        var traveller = context.Traveller;
        var session = vault.Session;

        // ADR-051 decision 2: one application per traveller; a new one only once the last is closed. The lock makes a second
        // click on Submit wait for the first, so it finds that application instead of creating another.
        // Read again with the lock: the first one also wrote to the profile (ADR-086).
        await session.RefreshAsync(traveller, global::NHibernate.LockMode.Upgrade, cancellationToken);
        // ADR-086: looked up before the draft goes, because replacing a draft is still the same application.
        var due = await IdentityChecks.DueAsync(session, traveller, cancellationToken);
        // ADR-083: one that was not paid yet is a draft, which the new application replaces.
        if (await OpenApplicationAsync(traveller.Id, cancellationToken) is { } open && !await DiscardIfDraftAsync(accountId, open, cancellationToken))
        {
            throw ServiceProblemException.Conflict("application-open", "you already have an application: add countries to it or renew it instead");
        }

        RequireIdentityCheck(due);

        foreach (var item in input.Items)
        {
            await ProductForAsync(item, cancellationToken);
        }

        await CheckInPersonRequirementAsync(traveller, input.Items.Select(i => i.Destination).ToList(), cancellationToken);
        await CheckCountryRulesAsync(context, [settings.Country, .. input.Items.Select(i => i.Destination)], cancellationToken);

        // ADR-049 decision 1, ADR-051 decision 1: who approves first. A citizen's own country, through its home
        // approval product; for a citizen of a country that is not a member, the member country that holds the profile.
        var (firstApproval, approver, homeProduct, primary) = await FirstApproverAsync(traveller, context.Personal.Nationality, input.Items, cancellationToken);

        // OP item 25: a service that requires another country's first approval cannot be that approval itself.
        foreach (var item in input.Items)
        {
            var (product, _) = await ProductForAsync(item, cancellationToken);
            if (product.Publication.FirstApproval == FirstApprovalModes.Required && ((homeProduct is null && primary is null) || ReferenceEquals(item, primary)))
            {
                throw ServiceProblemException.Invalid("first-approval-required", $"{item.Destination.ToUpperInvariant()} takes only applications that your home country or another chosen country approved first: choose another country to approve first");
            }
        }
        // ADR-073: one payment for every country is withdrawn; each country collects its own fee (the mode stays on the
        // submission for applications made before).
        traveller.IdentityUsedAt = context.Now;
        var submission = Submission.Create(Guid.CreateVersion7(), traveller.Id, firstApproval, approver, PaymentModes.PerCountry, context.Now);
        await session.SaveAsync(submission, cancellationToken);

        if (homeProduct is not null)
        {
            RequireForHome(context);
        }

        var gated = homeProduct is not null || primary is not null;
        var drafts = await CreateLinesAsync(context, submission.Id, input.Items, _ => renewing, homeProduct is not null, cancellationToken);
        foreach (var (draft, item) in drafts.Zip(input.Items))
        {
            var isPrimary = primary is not null && ReferenceEquals(item, primary);
            draft.Role = isPrimary ? DraftRole.Primary : DraftRole.Destination;
            draft.Status = !gated || isPrimary ? DraftStatus.Submitting : DraftStatus.WaitingForApproval;
            draft.NextAction = draft.Status == DraftStatus.WaitingForApproval
                ? firstApproval == FirstApprovalKind.Home ? $"Waiting for your home country ({approver}) to approve" : $"Waiting for {approver}, your first country, to decide"
                : "Waiting for the destination to acknowledge";
        }

        if (!gated)
        {
            // No home approval published by the traveller's own country: each destination receives its application at once.
            foreach (var draft in drafts)
            {
                await SendAsync(traveller, draft, null, null, cancellationToken);
            }

            Refresh(submission, drafts);
            return drafts.Select(d => ToView(d, submission)).ToList();
        }

        DestinationDraft gate;
        if (homeProduct is not null)
        {
            var (homeAnswers, homeSealed) = AnswersFor(approver, homeProduct.ProductCode, homeProduct.Publication, context.Personal.Nationality, new SubmissionItem(approver, homeProduct.ProductCode, false, input.HomeAnswers ?? []));
            gate = await CreateHomeGateAsync(accountId, context, submission.Id, homeProduct, JsonSerializer.Serialize(homeAnswers, Outbox.JsonOptions), homeSealed, null, cancellationToken);
        }
        else
        {
            gate = drafts.Single(d => d.Role == DraftRole.Primary);
        }

        submission.FirstApprovalDraftId = gate.Id;
        var waiting = drafts.Where(d => d.Id != gate.Id).ToList();

        var first = new FirstApprovalV1(firstApproval == FirstApprovalKind.Home ? "home" : "primary", waiting.Select(d => new WaitingDestinationV1(d.Destination, d.ProductCode)).ToList(), null);
        await SendAsync(traveller, gate, first, null, cancellationToken);
        var all = homeProduct is null ? drafts : [gate, .. drafts];
        Refresh(submission, all);
        return all.Select(d => ToView(d, submission)).ToList();
    }

    /// <summary>
    /// The item's current product, checked on its own: offered, not lanes-only, expedite and travel document accepted.
    /// Runs before the first-approval rule so the traveller hears about the item itself first.
    /// </summary>
    private async Task<(CatalogueItem Product, string TravelType)> ProductForAsync(SubmissionItem item, CancellationToken cancellationToken)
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

        return (product, travelType);
    }

    /// <summary>
    /// One line per chosen country, with its own consent, disclosure and documents (ADR-021, ADR-040). The caller sets
    /// each line's role and status; <paramref name="renewingFor"/> names the line an item renews, for its documents;
    /// <paramref name="homeApproves"/> adds the home country's risk level to what each line discloses (ADR-095).
    /// </summary>
    private async Task<List<DestinationDraft>> CreateLinesAsync(ApplyContext context, Guid submissionId, IReadOnlyList<SubmissionItem> items, Func<SubmissionItem, DestinationDraft?> renewingFor, bool homeApproves, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var traveller = context.Traveller;
        var drafts = new List<DestinationDraft>();
        foreach (var item in items)
        {
            var destination = item.Destination.ToUpperInvariant();
            var (product, travelType) = await ProductForAsync(item, cancellationToken);

            var carrying = context.Document;
            if (travelType != Core.Services.Identity.DocumentTypes.Passport)
            {
                carrying = await profiles.ActiveDocumentOfTypeAsync(traveller.Id, travelType, cancellationToken)
                    ?? throw ServiceProblemException.Conflict("no-document", $"add your {travelType} document to your profile first");
                if (carrying.ExpiresOn <= DateOnly.FromDateTime(context.Now.UtcDateTime))
                {
                    throw ServiceProblemException.Conflict("document-expired", $"your {travelType} document has expired");
                }
            }

            var (answers, sealedAnswers) = AnswersFor(destination, product.ProductCode, product.Publication, context.Personal.Nationality, item);
            var disclosed = await DisclosureForAsync(traveller.Id, destination, product.Publication, context, cancellationToken);
            var renewing = renewingFor(item);

            var draft = DestinationDraft.Create(Guid.CreateVersion7(), submissionId, traveller.Id, carrying.Id, destination, product.ProductCode, product.Version, item.Expedited, JsonSerializer.Serialize(answers, Outbox.JsonOptions), context.Now);
            draft.SealedAnswers = sealedAnswers;
            draft.Priority = item.Priority;
            draft.RenewsDraftId = renewing?.Id;
            draft.Role = DraftRole.Destination;
            await session.SaveAsync(draft, cancellationToken);

            // ADR-040, ADR-049, ADR-051: the documents this service asks for, copied from the profile and sent to this destination only.
            // ADR-063 (walkthrough item 12): minus the types this hosting country withholds from the destination; financial
            // documents go as files where the service takes financial evidence.
            var sentAttachments = await attachments.TakeForAsync(traveller, destination, product.ProductCode, product.Publication.Attachments, draft, renewing?.Id, cancellationToken,
                await WithheldForAsync(destination, cancellationToken), product.Publication.FinancialEvidence is FinancialEvidenceModes.Optional or FinancialEvidenceModes.Required);
            if (sentAttachments is not null)
            {
                disclosed = [.. disclosed, "attachments"];
            }

            if (homeApproves)
            {
                disclosed = [.. disclosed, HomeAssessmentField];
            }

            var consent = ConsentRecord.Create(Guid.CreateVersion7(), traveller.Id, destination, draft.Id, MessagePurposes.ApplicationProcessing, string.Join(',', disclosed), context.Now, ConsentNotices.Submission);

            consent.TermsVersion = context.TermsVersion;
            await session.SaveAsync(consent, cancellationToken);
            await vaultAudit.AppendAsync(session, new AuditEntry(traveller.AccountId.ToString(), renewing is null ? "application.submitted" : "application.renewal-submitted", AuditOutcomes.Succeeded, destination, TargetType: nameof(DestinationDraft), TargetId: draft.Id.ToString(), Purpose: MessagePurposes.ApplicationProcessing, CorrelationId: draft.Id.ToString()), cancellationToken);
            drafts.Add(draft);
        }

        return drafts;
    }

    /// <summary>What the traveller's own country receives with its home approval, besides what every country does (ADR-097).</summary>
    private static readonly IReadOnlyList<string> HomeFields = [.. DisclosedFields, "employer", "contact", "destinations"];

    /// <summary>ADR-097: a home country decides with the employment, the phone and the address of its own citizen, so they come first.</summary>
    private static void RequireForHome(ApplyContext context)
    {
        if (context.Employer is null)
        {
            throw ServiceProblemException.Invalid("employer", "your home country needs your employment: say in your profile whether you work, study, are retired or have no work");
        }

        if (context.Contact is null)
        {
            throw ServiceProblemException.Invalid("contact", "your home country needs your address and phone: add them to your profile first");
        }
    }

    /// <summary>ADR-049: the home approval line in the traveller's own country, sent with the list of waiting destinations by the caller.</summary>
    private async Task<DestinationDraft> CreateHomeGateAsync(Guid accountId, ApplyContext context, Guid submissionId, CatalogueItem homeProduct, string answersJson, string? sealedAnswers, Guid? renewedGateId, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var approver = settings.Country;
        var gate = DestinationDraft.Create(Guid.CreateVersion7(), submissionId, context.Traveller.Id, context.Document.Id, approver, homeProduct.ProductCode, homeProduct.Version, false, answersJson, context.Now);
        gate.SealedAnswers = sealedAnswers;
        gate.Role = DraftRole.HomeApproval;
        gate.RenewsDraftId = renewedGateId;
        gate.Status = DraftStatus.Submitting;
        gate.NextAction = "Waiting for your home country to acknowledge";
        await session.SaveAsync(gate, cancellationToken);

        // The documents the home approval itself asks for (ADR-049 as amended 23 December 2026), sent to this country only.
        // Its own withholding list is about other destinations, so nothing is withheld here.
        var sentAttachments = await attachments.TakeForAsync(context.Traveller, approver, homeProduct.ProductCode, homeProduct.Publication.Attachments, gate, renewedGateId, cancellationToken);
        IEnumerable<string> disclosed = sentAttachments is null ? HomeFields : HomeFields.Append("attachments");
        var consent = ConsentRecord.Create(Guid.CreateVersion7(), context.Traveller.Id, approver, gate.Id, MessagePurposes.ApplicationProcessing, string.Join(',', disclosed), context.Now, ConsentNotices.Submission);
        consent.TermsVersion = context.TermsVersion;
        await session.SaveAsync(consent, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "application.home-approval-requested", AuditOutcomes.Succeeded, approver, TargetType: nameof(DestinationDraft), TargetId: gate.Id.ToString(), Purpose: MessagePurposes.ApplicationProcessing, CorrelationId: gate.Id.ToString()), cancellationToken);
        return gate;
    }

    /// <summary>Marks the lines closed by a discard, so that a late payment reopens those and no line the traveller had withdrawn before.</summary>
    private const string DiscardedUnpaid = "Discarded before payment";
    private const string PaidButReplaced = "Paid after it was discarded; you have another application";

    /// <summary>ADR-083: the traveller drops an application that was not paid yet.</summary>
    public async Task DiscardAsync(Guid accountId, Guid submissionId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        await vault.Session.LockAsync(traveller, global::NHibernate.LockMode.Upgrade, cancellationToken);
        var submission = await vault.Session.GetAsync<Submission>(submissionId, cancellationToken);
        if (submission is null || submission.TravellerId != traveller.Id || submission.DiscardedAt is not null)
        {
            throw ServiceProblemException.NotFound("application");
        }

        if (!await DiscardIfDraftAsync(accountId, submission, cancellationToken))
        {
            throw ServiceProblemException.Conflict("not-draft", "this application was paid or is being decided: withdraw it instead");
        }
    }

    /// <summary>
    /// Closes an unpaid application here at once and tells the countries that hold it. A payment that arrives after this
    /// brings it back (ADR-084, <see cref="PaidAfterDiscardAsync"/>). False when it is no draft.
    /// </summary>
    private async Task<bool> DiscardIfDraftAsync(Guid accountId, Submission submission, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        await session.LockAsync(submission, global::NHibernate.LockMode.Upgrade, cancellationToken);
        var drafts = await session.Query<DestinationDraft>().Where(d => d.SubmissionId == submission.Id).ToListAsync(cancellationToken);
        if (!SubmissionStatusRules.IsDraft(Parts(submission, drafts)))
        {
            return false;
        }

        var now = timeProvider.GetUtcNow();
        foreach (var draft in drafts.Where(d => d.Status != DraftStatus.Withdrawn))
        {
            if (draft.Status != DraftStatus.WaitingForApproval)
            {
                await session.EnqueueAsync(Deployments.Node(draft.Destination), MessageTypes.Withdraw, MessagePurposes.ApplicationProcessing, draft.Id.ToString(), new WithdrawV1(draft.Id, "discarded by the traveller before payment", Discarded: true), now, cancellationToken);
            }

            draft.Status = DraftStatus.Withdrawn;
            draft.NextAction = DiscardedUnpaid;
            draft.CheckoutUrl = null;
            draft.UpdatedAt = now;
        }

        submission.DiscardedAt = now;
        Refresh(submission, drafts);
        await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "application.discarded", AuditOutcomes.Succeeded, TargetType: nameof(Submission), TargetId: submission.Id.ToString(), Reason: "before payment"), cancellationToken);
        await session.FlushAsync(cancellationToken);
        return true;
    }

    /// <summary>ADR-051 decision 2: the traveller's open application, if any (also one made before ADR-051).</summary>
    public async Task<Submission?> OpenApplicationAsync(Guid travellerId, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var candidates = await session.Query<Submission>()
            .Where(s => s.TravellerId == travellerId && s.InternalStatus != SubmissionInternalStatus.FirstApprovalRefused && s.InternalStatus != SubmissionInternalStatus.Withdrawn)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(cancellationToken);
        if (candidates.Count == 0)
        {
            return null;
        }

        var ids = candidates.Select(s => s.Id).ToList();
        var lines = (await session.Query<DestinationDraft>().Where(d => ids.Contains(d.SubmissionId)).ToListAsync(cancellationToken)).ToLookup(d => d.SubmissionId);
        return candidates.FirstOrDefault(s => !SubmissionStatusRules.IsClosed(s.InternalStatus, Parts(s, [.. lines[s.Id]])));
    }

    private static List<SubmissionPart> Parts(Submission submission, IReadOnlyList<DestinationDraft> drafts) =>
        drafts.Select(d => new SubmissionPart(d.Role, d.Status, d.Id == submission.FirstApprovalDraftId, d.IdentityCheckUrl is not null)).ToList();

    /// <summary>The first approval is in force: granted and its validity has not passed (none when there is no first approval).</summary>
    private static bool FirstApprovalInForce(DestinationDraft? gate, DateTimeOffset now) =>
        gate is null || (gate.Status == DraftStatus.Granted && (gate.ValidUntil is null || gate.ValidUntil > now));

    /// <summary>
    /// ADR-051 decision 3: adds countries to the open application. Only the new countries decide. They go at once when
    /// the first approval is in force, or wait for it while it is pending. Each is paid to its own country.
    /// </summary>
    public async Task<IReadOnlyList<DraftView>> AmendAsync(Guid accountId, Guid submissionId, SubmissionInput input, CancellationToken cancellationToken)
    {
        CheckItems(input.Items);
        var context = await ContextAsync(accountId, input.ConsentGiven, input.TermsVersion, cancellationToken);
        var session = vault.Session;
        var submission = await session.GetAsync<Submission>(submissionId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (submission is null || submission.TravellerId != context.Traveller.Id)
        {
            throw ServiceProblemException.NotFound("application");
        }

        var existing = await session.Query<DestinationDraft>().Where(d => d.SubmissionId == submission.Id).ToListAsync(cancellationToken);
        if (SubmissionStatusRules.IsClosed(submission.InternalStatus, Parts(submission, existing)))
        {
            throw ServiceProblemException.Conflict("application-closed", "this application is closed: make a new application instead");
        }

        await CheckInPersonRequirementAsync(context.Traveller, input.Items.Select(i => i.Destination).ToList(), cancellationToken);
        if (IsNational(context.Traveller, context.Personal.Nationality))
        {
            RefuseOwnCountry(input.Items);
        }

        await CheckCountryRulesAsync(context, input.Items.Select(i => i.Destination).ToList(), cancellationToken);

        foreach (var item in input.Items)
        {
            var destination = item.Destination.ToUpperInvariant();
            var lines = existing.Where(d => d.Destination == destination && d.Role != DraftRole.HomeApproval).OrderByDescending(d => d.CreatedAt).ToList();
            if (lines.Any(d => SubmissionStatusRules.BlocksAmendment(d.Status)))
            {
                throw ServiceProblemException.Invalid("items", $"{destination} is already in your application");
            }

            if (lines.Count > 0 && lines[0].Status is DraftStatus.Refused or DraftStatus.NotAccepted)
            {
                var wait = (await catalogue.ProfileAsync(destination, cancellationToken))?.ReapplyAfterDays ?? 0;
                var from = lines[0].UpdatedAt.AddDays(wait);
                if (from > context.Now)
                {
                    throw ServiceProblemException.Conflict("reapply-wait", $"{destination} accepts a new request from {from:yyyy-MM-dd}");
                }
            }

            if (lines.Any(d => d.Status == DraftStatus.Expired))
            {
                throw ServiceProblemException.Invalid("items", $"{destination} was granted before: renew it instead");
            }
        }

        var gate = submission.FirstApprovalDraftId is { } gateId ? existing.SingleOrDefault(d => d.Id == gateId) : null;
        if (gate is not null && gate.Status == DraftStatus.Granted && !FirstApprovalInForce(gate, context.Now))
        {
            throw ServiceProblemException.Conflict("approval-expired", $"the approval of {submission.FirstApprover} has expired: renew your application first");
        }

        var drafts = await CreateLinesAsync(context, submission.Id, input.Items, _ => null, submission.FirstApproval == FirstApprovalKind.Home, cancellationToken);
        foreach (var draft in drafts)
        {
            if (FirstApprovalInForce(gate, context.Now))
            {
                draft.NextAction = "Added to your application; waiting for the destination to acknowledge";
                await SendAsync(context.Traveller, draft, null, null, cancellationToken);
            }
            else
            {
                draft.Status = DraftStatus.WaitingForApproval;
                draft.NextAction = submission.FirstApproval == FirstApprovalKind.Home ? $"Waiting for your home country ({submission.FirstApprover}) to approve" : $"Waiting for {submission.FirstApprover}, your first country, to decide";
            }

            await vaultAudit.AppendAsync(session, new AuditEntry(accountId.ToString(), "application.amended", AuditOutcomes.Succeeded, draft.Destination, TargetType: nameof(Submission), TargetId: submission.Id.ToString(), Purpose: MessagePurposes.ApplicationProcessing, CorrelationId: draft.Id.ToString()), cancellationToken);
        }

        var all = existing.Concat(drafts).ToList();
        Refresh(submission, all);
        return all.Select(d => ToView(d, submission)).ToList();
    }

    /// <summary>
    /// ADR-051 decision 4: renews the granted or expired destination lines of an application at once, inside it: every one,
    /// or only those in <paramref name="chosen"/>.
    /// </summary>
    public async Task<IReadOnlyList<DraftView>> RenewApplicationAsync(Guid accountId, Guid submissionId, bool consentGiven, IReadOnlyList<Guid>? chosen, CancellationToken cancellationToken, int? termsVersion = null)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var submission = await vault.Session.GetAsync<Submission>(submissionId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (submission is null || submission.TravellerId != traveller.Id)
        {
            throw ServiceProblemException.NotFound("application");
        }

        var drafts = await vault.Session.Query<DestinationDraft>().Where(d => d.SubmissionId == submission.Id).ToListAsync(cancellationToken);
        var renewed = drafts.Select(d => d.RenewsDraftId).OfType<Guid>().ToHashSet();
        var due = drafts.Where(d => d.Role != DraftRole.HomeApproval && d.Status is DraftStatus.Granted or DraftStatus.Expired && !renewed.Contains(d.Id)).ToList();
        if (chosen is { Count: > 0 })
        {
            if (chosen.Any(id => !due.Any(d => d.Id == id)))
            {
                throw ServiceProblemException.Conflict("not-renewable", "one of the chosen countries cannot be renewed now");
            }

            due = due.Where(d => chosen.Contains(d.Id)).ToList();
        }

        if (due.Count == 0)
        {
            throw ServiceProblemException.Conflict("not-renewable", "nothing in this application can be renewed");
        }

        return await RenewLinesAsync(accountId, submission, drafts, due, consentGiven, termsVersion, cancellationToken);
    }

    /// <summary>
    /// ADR-028 one-step renewal inside the application (ADR-051 decision 4): a new line to the same destination and
    /// product, with the earlier answers. When the first approval has expired, the home country (or the primary country,
    /// which must be among the renewed lines) approves again first.
    /// </summary>
    private async Task<IReadOnlyList<DraftView>> RenewLinesAsync(Guid accountId, Submission submission, List<DestinationDraft> existing, IReadOnlyList<DestinationDraft> renewing, bool consentGiven, int? termsVersion, CancellationToken cancellationToken)
    {
        var context = await ContextAsync(accountId, consentGiven, termsVersion, cancellationToken);
        var session = vault.Session;
        foreach (var draft in renewing)
        {
            if (await session.Query<DestinationDraft>().AnyAsync(d => d.RenewsDraftId == draft.Id && d.Status != DraftStatus.NotAccepted && d.Status != DraftStatus.Withdrawn && d.Status != DraftStatus.Refused && d.Status != DraftStatus.NotForwarded, cancellationToken))
            {
                throw ServiceProblemException.Conflict("renewal-open", $"a renewal for {draft.Destination} is already under way");
            }
        }

        RequireIdentityCheck(await IdentityChecks.DueAsync(session, context.Traveller, cancellationToken));

        // ADR-037: sealed answers are sent again as they are; this service cannot read them.
        var items = renewing.Select(d => new SubmissionItem(d.Destination, d.ProductCode, false, d.SealedAnswers is null ? JsonSerializer.Deserialize<Dictionary<string, string>>(d.AnswersJson, Outbox.JsonOptions) ?? [] : [], d.Priority, SealedAnswers: d.SealedAnswers)).ToList();
        var byItem = items.Zip(renewing).ToDictionary(p => p.First, p => p.Second);
        var gate = submission.FirstApprovalDraftId is { } gateId ? existing.SingleOrDefault(d => d.Id == gateId) : null;
        var inForce = FirstApprovalInForce(gate, context.Now);
        SubmissionItem? primaryItem = null;
        if (!inForce && submission.FirstApproval == FirstApprovalKind.Primary)
        {
            primaryItem = items.FirstOrDefault(i => i.Destination == submission.FirstApprover)
                ?? throw ServiceProblemException.Conflict("renew-primary-first", $"the approval of {submission.FirstApprover} has expired: renew {submission.FirstApprover} first or together");
        }

        CatalogueItem? homeProduct = null;
        if (!inForce && submission.FirstApproval == FirstApprovalKind.Home)
        {
            homeProduct = await catalogue.HomeApprovalProductAsync(settings.Country, cancellationToken);
            if (homeProduct is not null)
            {
                RequireForHome(context);
            }
        }

        context.Traveller.IdentityUsedAt = context.Now;
        var drafts = await CreateLinesAsync(context, submission.Id, items, i => byItem[i], submission.FirstApproval == FirstApprovalKind.Home, cancellationToken);
        var lines = drafts.Zip(items).ToList();
        if (inForce || (homeProduct is null && primaryItem is null))
        {
            foreach (var (draft, _) in lines)
            {
                await SendAsync(context.Traveller, draft, null, null, cancellationToken);
            }
        }
        else
        {
            DestinationDraft newGate;
            if (homeProduct is not null)
            {
                newGate = await CreateHomeGateAsync(accountId, context, submission.Id, homeProduct, gate?.AnswersJson ?? "{}", gate?.SealedAnswers, gate?.Id, cancellationToken);
                drafts.Insert(0, newGate);
            }
            else
            {
                newGate = lines.Single(l => ReferenceEquals(l.Second, primaryItem)).First;
                newGate.Role = DraftRole.Primary;
            }

            submission.FirstApprovalDraftId = newGate.Id;
            var waiting = lines.Select(l => l.First).Where(d => d.Id != newGate.Id).ToList();
            foreach (var draft in waiting)
            {
                draft.Status = DraftStatus.WaitingForApproval;
                draft.NextAction = submission.FirstApproval == FirstApprovalKind.Home ? $"Waiting for your home country ({submission.FirstApprover}) to approve again" : $"Waiting for {submission.FirstApprover}, your first country, to decide again";
            }

            var first = new FirstApprovalV1(submission.FirstApproval == FirstApprovalKind.Home ? "home" : "primary", waiting.Select(d => new WaitingDestinationV1(d.Destination, d.ProductCode)).ToList(), null);
            await SendAsync(context.Traveller, newGate, first, null, cancellationToken);
        }

        var all = existing.Concat(drafts).ToList();
        Refresh(submission, all);
        return drafts.Select(d => ToView(d, submission)).ToList();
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
            // ADR-051 decision 1: this country holds the profile, is part of the application and decides first.
            var members = (await catalogue.CountryProfilesAsync(cancellationToken)).Where(p => p.Participation == ParticipationTiers.Full).Select(p => p.Country).ToList();
            return new FirstApprovalPreview("primary", settings.Country, null, null, null, await NeedsInPersonCheckAsync(traveller, members, cancellationToken));
        }

        var product = await catalogue.HomeApprovalProductAsync(settings.Country, cancellationToken);
        if (product is null)
        {
            return new FirstApprovalPreview("none", settings.Country, null, null, null);
        }

        return new FirstApprovalPreview("home", settings.Country, product.ProductCode, product.Name, product.Publication);
    }

    /// <summary>
    /// ADR-061 decision 6: the countries, among <paramref name="destinations"/>, that would not take this traveller's
    /// application now, because the traveller is partially verified for them and they accept only travellers a member's
    /// border has confirmed in person (as each counts confirmations). Empty for citizens and residents.
    /// </summary>
    public async Task<IReadOnlyList<string>> NeedsInPersonCheckAsync(Traveller traveller, IReadOnlyCollection<string> destinations, CancellationToken cancellationToken)
    {
        var level = PartialVerification.LevelOf(traveller.VettingBasis);
        if (level == VerificationLevels.Verified)
        {
            return [];
        }

        var confirmations = await profiles.ConfirmationsAsync(traveller.Id, cancellationToken);
        var refusing = new List<string>();
        foreach (var country in destinations.Select(d => d.ToUpperInvariant()).Distinct(StringComparer.Ordinal))
        {
            if (await catalogue.ProfileAsync(country, cancellationToken) is { AcceptsPartiallyVerified: false } profile
                && PartialVerification.IsPartialFor(level, confirmations, country, profile.TrustsOtherConfirmations))
            {
                refusing.Add(country);
            }
        }

        return refusing;
    }

    /// <summary>ADR-063 (walkthrough item 12): the document types this hosting country does not send to <paramref name="destination"/>.</summary>
    public async Task<IReadOnlySet<string>> WithheldForAsync(string destination, CancellationToken cancellationToken)
    {
        var prefix = $"{destination.ToUpperInvariant()}:";
        var host = await catalogue.ProfileAsync(settings.Country, cancellationToken);
        return (host?.WithheldDocuments ?? []).Where(w => w.StartsWith(prefix, StringComparison.Ordinal)).Select(w => w[prefix.Length..]).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// ADR-063 (walkthrough items 8 and 15): each country's own rules, checked before any payment: the youngest age it
    /// takes, how long the passport must still be valid, and whether it accepts only a passport whose chip VNTI verified.
    /// </summary>
    private async Task CheckCountryRulesAsync(ApplyContext context, IReadOnlyList<string> countries, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(context.Now.UtcDateTime);
        var problems = new List<string>();
        foreach (var country in countries.Select(c => c.ToUpperInvariant()).Distinct(StringComparer.Ordinal))
        {
            if (await catalogue.ProfileAsync(country, cancellationToken) is not { } profile)
            {
                continue;
            }

            if (CountryRules.AgeOn(context.Personal.DateOfBirth, today) < profile.MinimumAge)
            {
                problems.Add($"{country} takes applications from the age of {profile.MinimumAge}");
            }

            if (context.Document.ExpiresOn < today.AddMonths(profile.MinimumPassportValidityMonths))
            {
                problems.Add($"{country} needs your passport to be valid for at least {profile.MinimumPassportValidityMonths} more months");
            }

            if (profile.ChipPassportRequired && context.Document.ChipStatus != ChipStatus.Verified)
            {
                problems.Add($"{country} accepts only a passport whose chip was read and verified: read your passport chip with the VNTI app");
            }
        }

        if (problems.Count > 0)
        {
            throw ServiceProblemException.Invalid("country-rules", string.Join("; ", problems) + ". Nothing has been charged.");
        }
    }

    /// <summary>
    /// ADR-061 decision 7: refuses, before any payment, a submission or amendment that names a country which would not
    /// take the application yet. When every chosen country refuses, the message says so (the deadlock).
    /// </summary>
    private async Task CheckInPersonRequirementAsync(Traveller traveller, IReadOnlyList<string> destinations, CancellationToken cancellationToken)
    {
        var refusing = await NeedsInPersonCheckAsync(traveller, destinations, cancellationToken);
        if (refusing.Count == 0)
        {
            return;
        }

        throw ServiceProblemException.Invalid(
            refusing.Count == destinations.Count ? "in-person-check-required" : "in-person-check-required-some",
            refusing.Count == destinations.Count
                ? "None of the countries you chose takes your application yet: each needs a member country's border to confirm you in person at an entry first. Nothing has been charged. Enter a member country that takes your application, then apply here again."
                : $"{string.Join(", ", refusing)} take applications only after a member country's border has confirmed you in person at an entry. Remove them for now; nothing has been charged.");
    }

    /// <summary>A citizen of this home service's country (vetting basis home, or nationality before the basis is set).</summary>
    private bool IsNational(Traveller traveller, string nationality) =>
        traveller.VettingBasis == VettingBases.Home || (traveller.VettingBasis is null && string.Equals(nationality, settings.NationalityCode, StringComparison.Ordinal));

    /// <summary>
    /// Walkthrough item 16 (ADR-063): a member country's citizen never names their own country as a destination. That
    /// country takes part through its home approval, which runs first by itself.
    /// </summary>
    private void RefuseOwnCountry(IReadOnlyList<SubmissionItem> items)
    {
        if (items.Any(i => string.Equals(i.Destination, settings.Country, StringComparison.OrdinalIgnoreCase)))
        {
            throw ServiceProblemException.Invalid("items", $"{settings.Country} is your own country: it approves your application first by itself, so do not choose it as a destination");
        }
    }

    /// <summary>
    /// ADR-049 decision 1, ADR-051 decision 1: the first approver. A national of this home service's country goes to its
    /// home approval product (none published: no home stage, as before ADR-049). A citizen of a country that is not a
    /// member is hosted by this country, which must be in the application and decides first.
    /// </summary>
    private async Task<(FirstApprovalKind Kind, string Approver, CatalogueItem? HomeProduct, SubmissionItem? Primary)> FirstApproverAsync(Traveller traveller, string nationality, IReadOnlyList<SubmissionItem> items, CancellationToken cancellationToken)
    {
        if (IsNational(traveller, nationality))
        {
            RefuseOwnCountry(items);
            if (items.Any(i => i.Primary))
            {
                throw ServiceProblemException.Invalid("primary", "your home country approves first; a primary country is only for citizens of countries that are not members");
            }

            return (FirstApprovalKind.Home, settings.Country, await catalogue.HomeApprovalProductAsync(settings.Country, cancellationToken), null);
        }

        // ADR-051 decision 1: the member country that holds the profile decides first and is part of every application.
        var country = settings.Country;
        if (items.Any(i => i.Primary && !string.Equals(i.Destination, country, StringComparison.OrdinalIgnoreCase)))
        {
            throw ServiceProblemException.Invalid("primary", $"{country}, the member country that holds your profile, decides first");
        }

        var primary = items.FirstOrDefault(i => string.Equals(i.Destination, country, StringComparison.OrdinalIgnoreCase))
            ?? throw ServiceProblemException.Invalid("primary", $"your application must include {country}, the member country that holds your profile");
        if (await catalogue.ProfileAsync(country, cancellationToken) is { AcceptsNonMemberNationals: false })
        {
            throw ServiceProblemException.Invalid("primary", $"{country} does not take applications from citizens of countries that are not members");
        }

        return (FirstApprovalKind.Primary, country, null, primary);
    }

    /// <summary>The fields a destination receives (and the consent records), from what its product asks for. Throws when the profile lacks something required.</summary>
    private async Task<List<string>> DisclosureForAsync(Guid travellerId, string destination, ProductPublication publication, ApplyContext context, CancellationToken cancellationToken)
    {
        var (financial, names, employer) = (context.Financial, context.Names, context.Employer);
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

        // OP item 25: which country approved first, and when, goes only where the service uses it. A service that
        // requires it is checked when the first approver is known (SubmitAsync) and again at the destination's intake.
        if (FirstApprovalModes.Uses(publication.FirstApproval))
        {
            disclosed.Add(FirstApprovalField);
        }

        // ADR-028: the employer goes only where the product asks for it.

        if (identity?.EmployerRequired == true && employer is null)
        {
            throw ServiceProblemException.Invalid("employer", $"{destination} needs your employer or sponsoring organisation: add it to your profile first");
        }

        if (identity?.Employer == true && employer is not null)
        {
            disclosed.Add("employer");
        }

        // ADR-051 decision 6: the address and phone go only where the service asks for them.
        if (identity?.AddressRequired == true && context.Contact is null)
        {
            throw ServiceProblemException.Invalid("contact", $"{destination} needs your address and phone: add them to your profile first");
        }

        if (identity?.Address == true && context.Contact is not null)
        {
            disclosed.Add("contact");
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

        var firstApproved = disclosed.Contains(FirstApprovalField) ? await FirstApprovedAsync(draft, cancellationToken) : null;

        var employer = disclosed.Contains("employer") ? ReadEmployer(traveller) : null;
        var contact = disclosed.Contains("contact") ? profiles.ReadContact(traveller) : null;
        var sentAttachments = disclosed.Contains("attachments") ? await attachments.SentWithAsync(draft.Id, cancellationToken) : null;
        var answers = draft.SealedAnswers is null ? JsonSerializer.Deserialize<Dictionary<string, string>>(draft.AnswersJson, Outbox.JsonOptions) ?? [] : [];
        var renews = draft.RenewsDraftId is { } renewed ? (await session.GetAsync<DestinationDraft>(renewed, cancellationToken))?.ApplicationNumber : null;
        var evidence = await EvidenceForAsync(traveller.Id, passport?.Id ?? carrying.Id, cancellationToken);
        // ADR-061 decisions 3 to 5: the internal verification level and in-person confirmations go to every destination;
        // the residence permit's expiry only to the residency country, whose approval it caps.
        var residence = traveller.VettingBasis == VettingBases.Resident && traveller.ResidenceValidUntil is { } permitEnd && string.Equals(draft.Destination, settings.Country, StringComparison.OrdinalIgnoreCase)
            ? new ResidenceV1(settings.Country, permitEnd)
            : null;
        var applicant = new ApplicantData(personal.GivenNames, personal.Surname, personal.DateOfBirth, personal.Nationality, sentNames is { Count: > 0 } ? sentNames : null, traveller.VettingBasis,
            PartialVerification.LevelOf(traveller.VettingBasis), await profiles.ConfirmationsAsync(traveller.Id, cancellationToken), residence);
        var mapping = await SubjectForAsync(traveller.Id, draft.Destination, cancellationToken);
        var package = new SubmissionPackageV1(draft.Id, draft.SubmissionId, mapping.SubjectId, draft.ProductCode, draft.ProductVersion, draft.Expedited, applicant, await DocumentDataAsync(carrying, cancellationToken), evidence, answers, consent.Id, disclosed, financial, supportingData,
            draft.Priority, firstApproved, employer, renews, draft.SealedAnswers, sentAttachments, firstApproval, prepaid, contact,
            draft.WithheldAttachments?.Split(',', StringSplitOptions.RemoveEmptyEntries),
            // ADR-076: only under a consent whose text says so; one given before does not cover the photos.
            disclosed.Contains(FacePhotos.DisclosedField) ? await photos.ForPackageAsync(traveller.Id, cancellationToken) : null);
        if (disclosed.Contains(HomeAssessmentField) && await HomeAssessmentAsync(draft, cancellationToken) is { } assessment)
        {
            // Sealed to the destination's own key where it publishes one, so nobody on the way reads it.
            package = directory.AnswerKeyFor(draft.Destination) is { } key
                ? package with { SealedHomeAssessment = Vnti.Contracts.Credentials.SealedAnswers.Seal(draft.ProductCode, new Dictionary<string, string> { [HomeAssessmentField] = JsonSerializer.Serialize(assessment, Outbox.JsonOptions) }, System.Text.Json.Nodes.JsonNode.Parse(key.Jwk)!.AsObject()) }
                : package with { HomeAssessment = assessment };
        }

        draft.Status = DraftStatus.Submitting;
        draft.UpdatedAt = now;
        await session.EnqueueAsync(Deployments.Node(draft.Destination), MessageTypes.SubmissionPackage, MessagePurposes.ApplicationProcessing, draft.Id.ToString(), package, now, cancellationToken);
    }

    /// <summary>The disclosed-field name under which a destination receives the home country's risk level and note (ADR-095).</summary>
    public const string HomeAssessmentField = "homeAssessment";

    /// <summary>ADR-095: what the home country told with its approval; null for an approval from before, or when the home country did not approve this application.</summary>
    private async Task<HomeAssessmentV1?> HomeAssessmentAsync(DestinationDraft draft, CancellationToken cancellationToken)
    {
        var submission = await vault.Session.GetAsync<Submission>(draft.SubmissionId, cancellationToken);
        if (submission is not { FirstApproval: FirstApprovalKind.Home, FirstApprovalDraftId: { } gateId } || gateId == draft.Id)
        {
            return null;
        }

        var gate = await vault.Session.GetAsync<DestinationDraft>(gateId, cancellationToken);
        return protector.UnprotectOptional(gate?.HomeAssessmentProtected) is { } json ? JsonSerializer.Deserialize<HomeAssessmentV1>(json, Outbox.JsonOptions) : null;
    }

    /// <summary>The disclosed-field name under which a destination receives the first approval (OP item 25).</summary>
    public const string FirstApprovalField = "firstApproval";

    /// <summary>
    /// OP item 25: the country that approved this line's application first, when another line of the same application
    /// is that approval and it was granted. Null for the first approval itself and for an application without one.
    /// </summary>
    private async Task<FirstApprovedV1?> FirstApprovedAsync(DestinationDraft draft, CancellationToken cancellationToken)
    {
        var submission = await vault.Session.GetAsync<Submission>(draft.SubmissionId, cancellationToken);
        if (submission?.FirstApprovalDraftId is not { } gateId || gateId == draft.Id)
        {
            return null;
        }

        var gate = await vault.Session.GetAsync<DestinationDraft>(gateId, cancellationToken);
        return gate is { Status: DraftStatus.Granted }
            ? new FirstApprovedV1(submission.FirstApprover, submission.FirstApproval == FirstApprovalKind.Home ? "home" : "primary", gate.UpdatedAt)
            : null;
    }

    public async Task<IReadOnlyList<DraftView>> ListAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var drafts = await vault.Session.Query<DestinationDraft>().Where(d => d.TravellerId == traveller.Id).OrderByDescending(d => d.CreatedAt).ToListAsync(cancellationToken);
        var submissions = (await vault.Session.Query<Submission>().Where(s => s.TravellerId == traveller.Id).ToListAsync(cancellationToken)).ToDictionary(s => s.Id);
        return drafts.Where(d => submissions.GetValueOrDefault(d.SubmissionId)?.DiscardedAt is null).Select(d => ToView(d, submissions.GetValueOrDefault(d.SubmissionId))).ToList();
    }

    /// <summary>ADR-079: who is signed in, or null when the account no longer exists or was switched off.</summary>
    public async Task<TravellerSessionView?> SessionAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await vault.Session.GetAsync<UserAccount>(accountId, cancellationToken);
        if (account is not { Active: true, Kind: AccountKind.Traveller })
        {
            return null;
        }

        var applied = await vault.Session.Query<Submission>().AnyAsync(s => s.DiscardedAt == null && vault.Session.Query<Traveller>().Any(t => t.AccountId == accountId && t.Id == s.TravellerId), cancellationToken);
        return new TravellerSessionView(account.Id, account.Email, account.DisplayName, applied);
    }

    /// <summary>ADR-049: the traveller's submissions, each with its external status and its applications.</summary>
    public async Task<IReadOnlyList<SubmissionView>> SubmissionsAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var submissions = await vault.Session.Query<Submission>().Where(s => s.TravellerId == traveller.Id && s.DiscardedAt == null).OrderByDescending(s => s.CreatedAt).Take(100).ToListAsync(cancellationToken);
        var ids = submissions.Select(s => s.Id).ToList();
        var drafts = (await vault.Session.Query<DestinationDraft>().Where(d => ids.Contains(d.SubmissionId)).ToListAsync(cancellationToken)).ToLookup(d => d.SubmissionId);
        var gateDocuments = drafts.SelectMany(g => g).Where(d => submissions.Any(s => s.FirstApprovalDraftId == d.Id)).Select(d => d.DocumentId).Distinct().ToList();
        var expiries = (await vault.Session.Query<TravelDocument>().Where(d => gateDocuments.Contains(d.Id)).ToListAsync(cancellationToken)).ToDictionary(d => d.Id, d => d.ExpiresOn);
        var open = submissions.FirstOrDefault(s => !SubmissionStatusRules.IsClosed(s.InternalStatus, Parts(s, [.. drafts[s.Id]])));
        return submissions.Select(s =>
        {
            var gate = drafts[s.Id].FirstOrDefault(d => d.Id == s.FirstApprovalDraftId);
            DateTimeOffset? approvedUntil = null;
            if (gate is { Status: DraftStatus.Granted or DraftStatus.Expired, ValidUntil: { } until })
            {
                approvedUntil = expiries.TryGetValue(gate.DocumentId, out var expires) && new DateTimeOffset(expires.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) is var end && end < until ? end : until;
            }

            var parts = Parts(s, [.. drafts[s.Id]]);
            var (main, sub) = SubmissionStatusRules.Progress(parts);
            // ADR-083: a draft can be changed, so the traveller's answers come back with it (never sealed ones).
            var changeable = SubmissionStatusRules.IsDraft(parts);
            return new SubmissionView(s.Id, s.FirstApproval, s.FirstApprover, s.PaymentMode, s.ExternalStatus, s.CompletedAt, s.CardReleasedAt, s.CreatedAt,
                drafts[s.Id].OrderBy(d => d.Role == DraftRole.Destination ? 1 : 0).ThenBy(d => d.Destination, StringComparer.Ordinal).ThenBy(d => d.CreatedAt)
                    .Select(d => changeable && d.SealedAnswers is null ? ToView(d, s) with { Answers = JsonSerializer.Deserialize<Dictionary<string, string>>(d.AnswersJson, Outbox.JsonOptions) } : ToView(d, s)).ToList(),
                ReferenceEquals(s, open), approvedUntil, main, sub);
        }).ToList();
    }

    /// <summary>
    /// The traveller answers the destination's question. O37: with the documents the request names (one file each) and
    /// the answers to its form; the answer is checked here and again by the destination.
    /// </summary>
    public async Task RespondAsync(Guid accountId, Guid draftId, Guid requestId, string? response, IReadOnlyDictionary<string, string>? answers, IReadOnlyList<ReplyFile>? files, CancellationToken cancellationToken)
    {
        var draft = await OwnDraftAsync(accountId, draftId, cancellationToken);
        // ADR-092: one answer to a question, also when two pages or a phone and a browser send at the same moment.
        await vault.Session.RefreshAsync(draft, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (draft.AnsweredRequestId == requestId)
        {
            throw ServiceProblemException.Conflict("already-answered", "you already answered this question; the country has your answer");
        }

        if (draft.Status != DraftStatus.InformationRequested || draft.InformationRequest is null)
        {
            throw ServiceProblemException.Conflict("no-request", "there is no open question on this application");
        }

        var request = JsonSerializer.Deserialize<InformationRequestView>(draft.InformationRequest, Outbox.JsonOptions)!;
        if (request.Id != requestId)
        {
            throw ServiceProblemException.Conflict("no-request", "this question was replaced; reload the page");
        }

        var text = (response ?? string.Empty).Trim();
        var formAnswers = InformationReplies.FormAnswers(request.Form, answers);
        var problems = InformationReplies.Problems(request, text, formAnswers, (files ?? []).Select(f => f.Code).ToList());
        if (problems.Count > 0)
        {
            throw ServiceProblemException.Invalid("response", string.Join("; ", problems));
        }

        var sent = files is { Count: > 0 } ? await attachments.ReplyFilesAsync(accountId, draft, files, cancellationToken) : null;
        var now = timeProvider.GetUtcNow();
        draft.Status = DraftStatus.Resubmitted;
        draft.NextAction = "Answer sent to the destination";
        draft.InformationRequest = null;
        draft.RespondBy = null;
        draft.AnsweredRequestId = requestId;
        draft.InformationAnswerProtected = protector.Protect(JsonSerializer.Serialize(new InformationAnswerView(requestId, request.Question, text.Length == 0 ? null : text,
            InformationReplies.Labelled(request.Form, formAnswers).Select(a => new AnsweredField(a.Label, a.Value)).ToList(),
            (files ?? []).Select(f => InformationReplies.NameOf(request, f.Code)).ToList(), now), Outbox.JsonOptions));
        draft.UpdatedAt = now;
        await vault.Session.EnqueueAsync(Deployments.Node(draft.Destination), MessageTypes.ApplicantResponse, MessagePurposes.ApplicationProcessing, draft.Id.ToString(),
            new ApplicantResponseV1(draft.Id, requestId, text, formAnswers.Count == 0 ? null : formAnswers, sent), timeProvider.GetUtcNow(), cancellationToken);
        await vaultAudit.AppendAsync(vault.Session, new AuditEntry(accountId.ToString(), "application.information-provided", AuditOutcomes.Succeeded, draft.Destination, TargetType: nameof(DestinationDraft), TargetId: draft.Id.ToString(),
            Reason: $"{sent?.Count ?? 0} document(s), {formAnswers.Count} form answer(s)"), cancellationToken);
        await RefreshAsync(draft.SubmissionId, cancellationToken);
    }

    public async Task WithdrawAsync(Guid accountId, Guid draftId, CancellationToken cancellationToken)
    {
        var draft = await OwnDraftAsync(accountId, draftId, cancellationToken);
        if (draft.Status is DraftStatus.Granted or DraftStatus.Suspended or DraftStatus.Refused or DraftStatus.Withdrawn or DraftStatus.Revoked or DraftStatus.NotAccepted or DraftStatus.NotForwarded)
        {
            throw ServiceProblemException.Conflict("final", "this application is already decided");
        }

        if (draft.Status == DraftStatus.WaitingForApproval)
        {
            // ADR-049: never sent, so nothing to tell the destination.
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

        if (await session.GetAsync<Submission>(draft.SubmissionId, cancellationToken) is { DiscardedAt: not null } discarded)
        {
            // ADR-083: closed by the traveller; a message that crossed the withdrawal does not bring it back, a payment does (ADR-084).
            if (!status.PaidAfterDiscard || !await PaidAfterDiscardAsync(discarded, draft, newStatus, cancellationToken) || newStatus == DraftStatus.Withdrawn)
            {
                return;
            }
        }

        var statusChanged = draft.Status != newStatus;
        draft.Status = newStatus;
        draft.ApplicationNumber = string.IsNullOrEmpty(status.ApplicationNumber) ? draft.ApplicationNumber : status.ApplicationNumber;
        draft.NextAction = status.NextAction;
        draft.QuoteJson = status.Quote is null ? draft.QuoteJson : JsonSerializer.Serialize(status.Quote, Outbox.JsonOptions);
        draft.CheckoutUrl = newStatus == DraftStatus.PaymentRequired ? status.CheckoutUrl ?? draft.CheckoutUrl : null;
        // ADR-034: the destination's identity session link stays until the destination sends any other update.
        draft.IdentityCheckUrl = status.IdentityCheckUrl;
        draft.InformationRequest = status.InformationRequest is null ? null : JsonSerializer.Serialize(status.InformationRequest, Outbox.JsonOptions);
        draft.RespondBy = status.InformationRequest?.RespondBy;
        if (status.InformationRequest is not null)
        {
            draft.InformationAnswerProtected = null;
        }

        if (status.HomeAssessment is not null && draft.Role == DraftRole.HomeApproval && newStatus == DraftStatus.Granted)
        {
            draft.HomeAssessmentProtected = protector.Protect(JsonSerializer.Serialize(status.HomeAssessment, Outbox.JsonOptions));
        }

        // ADR-094: what the traveller is told about an approval that was suspended, or is valid again.
        draft.SuspendedUntil = newStatus == DraftStatus.Suspended ? status.SuspendedUntil : null;
        draft.ReinstatedAt = newStatus != DraftStatus.Granted ? null : status.Reinstated ? timeProvider.GetUtcNow() : draft.ReinstatedAt;
        if (status.CredentialJws is not null)
        {
            draft.CredentialJws = status.CredentialJws;
        }

        if (status.WalletOffer is not null)
        {
            draft.WalletOffer = status.WalletOffer;
            draft.WalletTxCodeProtected = protector.ProtectOptional(status.WalletTxCode);
        }

        if (newStatus is DraftStatus.Suspended or DraftStatus.Revoked or DraftStatus.RequiresRelink)
        {
            draft.CredentialJws = null;
        }

        if (newStatus is DraftStatus.Suspended or DraftStatus.Revoked or DraftStatus.RequiresRelink or DraftStatus.Expired)
        {
            draft.WalletOffer = null;
            draft.WalletTxCodeProtected = null;
        }

        // ADR-063 (walkthrough item 13): the destination's reason and note for the traveller; this country's staff see
        // only the code (the note is stored encrypted and shown to the traveller alone). ADR-089: a new status without a
        // reason (an approval, or a country that does not show it) also clears the reason of the status before it.
        if ((status.ReasonCode is not null || statusChanged) && newStatus is DraftStatus.Granted or DraftStatus.Refused or DraftStatus.Suspended or DraftStatus.Revoked)
        {
            draft.DecisionReasonCode = status.ReasonCode;
            draft.DecisionReasonLabelJson = status.ReasonLabel is null ? null : JsonSerializer.Serialize(status.ReasonLabel, Outbox.JsonOptions);
            draft.DecisionNoteProtected = protector.ProtectOptional(status.TravellerNote);
        }

        draft.ValidUntil = status.ValidUntil ?? draft.ValidUntil;
        draft.UpdatedAt = timeProvider.GetUtcNow();

        var traveller = await session.GetAsync<Traveller>(draft.TravellerId, cancellationToken);
        // Nothing new for the traveller (an internal move, or the answer they just sent): no e-mail.
        if (!statusChanged && status.InformationRequest is null && !status.Reinstated && string.IsNullOrEmpty(status.NextAction))
        {
            await AdvanceAsync(traveller, draft, cancellationToken);
            return;
        }

        var (subject, body, _) = TravellerNotices.ForStatus(traveller.PreferredLanguage, status.Notices, draft.ApplicationNumber ?? draft.Destination, draft.Destination, newStatus, status.NextAction, status.SuspendedUntil, status.Reinstated);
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
    /// ADR-084: a discarded application was paid after all (a second tab, a late confirmation). Fees are not refunded, so
    /// it is open again as paid, unless the traveller has another application by now: then it stays closed and the
    /// country's settlement report shows the payment. True when it is open again.
    /// </summary>
    private async Task<bool> PaidAfterDiscardAsync(Submission submission, DestinationDraft draft, DraftStatus status, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var now = timeProvider.GetUtcNow();
        // The lock a new application takes too, so there is never one of each.
        var traveller = await session.GetAsync<Traveller>(draft.TravellerId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        var node = Deployments.Node(draft.Destination);
        if (await OpenApplicationAsync(traveller.Id, cancellationToken) is not null)
        {
            if (draft.NextAction == PaidButReplaced)
            {
                return false;
            }

            draft.NextAction = PaidButReplaced;
            draft.UpdatedAt = now;
            if (status != DraftStatus.Withdrawn)
            {
                await session.EnqueueAsync(node, MessageTypes.Withdraw, MessagePurposes.ApplicationProcessing, draft.Id.ToString(), new WithdrawV1(draft.Id, "discarded by the traveller, who has another application", Discarded: true, Replaced: true), now, cancellationToken);
            }

            await NotifyAsync(TravellerNotices.PaidAfterDiscard(traveller.PreferredLanguage, draft.Destination, reopened: false), "application.paid-but-replaced");
            return false;
        }

        submission.DiscardedAt = null;
        submission.CompletedAt = null;
        var drafts = await session.Query<DestinationDraft>().Where(d => d.SubmissionId == submission.Id).ToListAsync(cancellationToken);
        foreach (var waiting in drafts.Where(d => d.Id != draft.Id && d.NextAction == DiscardedUnpaid && draft.Id == submission.FirstApprovalDraftId))
        {
            waiting.Status = DraftStatus.WaitingForApproval;
            waiting.NextAction = submission.FirstApproval == FirstApprovalKind.Home ? $"Waiting for your home country ({submission.FirstApprover}) to approve" : $"Waiting for {submission.FirstApprover}, your first country, to decide";
            waiting.UpdatedAt = now;
        }

        draft.Status = DraftStatus.InAssessment;
        draft.NextAction = null;
        draft.UpdatedAt = now;
        if (status == DraftStatus.Withdrawn)
        {
            await session.EnqueueAsync(node, MessageTypes.Reinstate, MessagePurposes.ApplicationProcessing, draft.Id.ToString(), new ReinstateV1(draft.Id), now, cancellationToken);
        }

        Refresh(submission, drafts);
        await NotifyAsync(TravellerNotices.PaidAfterDiscard(traveller.PreferredLanguage, draft.Destination, reopened: true), "application.reinstated");
        return true;

        async Task NotifyAsync((string Subject, string Body) notice, string action)
        {
            await session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.NotifyTraveller, MessagePurposes.TravellerNotification, draft.Id.ToString(),
                new NotifyTravellerV1(traveller.AccountId, notice.Subject, notice.Body), now, cancellationToken);
            await vaultAudit.AppendAsync(session, new AuditEntry(node, action, AuditOutcomes.Succeeded, draft.Destination, TargetType: nameof(Submission), TargetId: submission.Id.ToString(), Reason: "paid after the traveller discarded it", CorrelationId: draft.Id.ToString()), cancellationToken);
        }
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
                foreach (var next in drafts.Where(d => d.Status is DraftStatus.NotForwarded or DraftStatus.WaitingForApproval).ToList())
                {
                    var prepaid = next.PrepaidJson is null ? null : JsonSerializer.Deserialize<PrepaidV1>(next.PrepaidJson, Outbox.JsonOptions)! with { Reference = draft.ApplicationNumber ?? draft.Id.ToString() };
                    next.PrepaidJson = prepaid is null ? null : JsonSerializer.Serialize(prepaid, Outbox.JsonOptions);
                    var held = next.Status == DraftStatus.NotForwarded;
                    await SendAsync(traveller, next, null, prepaid, cancellationToken);
                    next.NextAction = held ? $"Approved by {submission.FirstApprover} on reconsideration; sent to the destination"
                        : submission.FirstApproval == FirstApprovalKind.Home ? "Approved by your home country; sent to the destination" : $"Approved by {submission.FirstApprover}; sent to the destination";
                }
            }
            else if (SubmissionStatusRules.StopsForwarding(draft.Status) && waiting.Count > 0)
            {
                foreach (var next in waiting)
                {
                    // A fee collected for it stays with it (ADR-084): a grant on reconsideration sends it as paid.
                    next.Status = DraftStatus.NotForwarded;
                    next.NextAction = submission.FirstApproval == FirstApprovalKind.Home ? "Not sent: your home country did not approve the application" : $"Not sent: {submission.FirstApprover} did not approve the application";
                    next.UpdatedAt = now;
                }

                await session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.NotifyTraveller, MessagePurposes.TravellerNotification, submission.Id.ToString(),
                    new NotifyTravellerV1(traveller.AccountId, "Your other applications were not sent", $"{submission.FirstApprover} did not approve your application, so {string.Join(", ", waiting.Select(w => w.Destination))} did not receive it."), now, cancellationToken);
            }
        }

        var wasCompleted = submission.InternalStatus == SubmissionInternalStatus.Completed;
        Refresh(submission, drafts);
        // ADR-051: an application completed again after an amendment or renewal adds the new countries to the card.
        if (!wasCompleted && submission.InternalStatus == SubmissionInternalStatus.Completed)
        {
            await cards.ReleaseAsync(submission, drafts, cancellationToken);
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
            if (!wasCompleted && submission.InternalStatus == SubmissionInternalStatus.Completed)
            {
                await cards.ReleaseAsync(submission, drafts, cancellationToken);
            }
        }
    }

    private void Refresh(Submission submission, IReadOnlyList<DestinationDraft> drafts)
    {
        var (internalStatus, externalStatus) = SubmissionStatusRules.Compute(Parts(submission, drafts));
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
    /// One-step renewal (ADR-028) of one country, inside its application (ADR-051 decision 4): a new line to the same
    /// destination and product, at its current version, with the earlier answers and the current profile. Not an
    /// extension: the destination decides again.
    /// </summary>
    public async Task<IReadOnlyList<DraftView>> RenewAsync(Guid accountId, Guid draftId, bool consentGiven, CancellationToken cancellationToken, int? termsVersion = null)
    {
        var draft = await OwnDraftAsync(accountId, draftId, cancellationToken);
        if (draft.Status is not (DraftStatus.Granted or DraftStatus.Expired) || draft.Role == DraftRole.HomeApproval)
        {
            throw ServiceProblemException.Conflict("not-renewable", "only a granted or expired authorisation can be renewed");
        }

        var submission = await vault.Session.GetAsync<Submission>(draft.SubmissionId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (submission is null)
        {
            // Made before ADR-049: no application record, so the renewal starts a new application.
            if (await vault.Session.Query<DestinationDraft>().AnyAsync(d => d.RenewsDraftId == draft.Id && d.Status != DraftStatus.NotAccepted && d.Status != DraftStatus.Withdrawn && d.Status != DraftStatus.Refused, cancellationToken))
            {
                throw ServiceProblemException.Conflict("renewal-open", "a renewal of this authorisation is already under way");
            }

            var answers = draft.SealedAnswers is null ? JsonSerializer.Deserialize<Dictionary<string, string>>(draft.AnswersJson, Outbox.JsonOptions) ?? [] : [];
            return await SubmitAsync(accountId, new SubmissionInput([new SubmissionItem(draft.Destination, draft.ProductCode, false, answers, draft.Priority, SealedAnswers: draft.SealedAnswers)], consentGiven, TermsVersion: termsVersion), draft, cancellationToken);
        }

        var existing = await vault.Session.Query<DestinationDraft>().Where(d => d.SubmissionId == submission.Id).ToListAsync(cancellationToken);
        return await RenewLinesAsync(accountId, submission, existing, [draft], consentGiven, termsVersion, cancellationToken);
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
            employer = NormaliseEmployer(employer);
        }

        var session = vault.Session;
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        traveller.EmployerProtected = employer is null ? null : protector.Protect(JsonSerializer.Serialize(employer, Outbox.JsonOptions));
        traveller.EmployerUpdatedAt = now;
        traveller.UpdatedAt = now;

        var live = new[] { DraftStatus.Submitting, DraftStatus.Submitted, DraftStatus.PaymentRequired, DraftStatus.InAssessment, DraftStatus.InformationRequested, DraftStatus.Resubmitted, DraftStatus.UnderReconsideration, DraftStatus.Granted, DraftStatus.RequiresRelink };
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
    private (Dictionary<string, string> Answers, string? Sealed) AnswersFor(string destination, string productCode, ProductPublication publication, string? nationality, SubmissionItem item)
    {
        // ADR-059: the service's questions and the fields of the form this destination set for the traveller's nationality.
        var questions = publication.QuestionsFor(nationality);
        var lookups = publication.Lookups;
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

        if (publication.FormFor(nationality)?.Layout?.InvalidAnswer(answers) is { } badField)
        {
            throw ServiceProblemException.Invalid("answers", $"{destination}: check your answer to {badField}");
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

    /// <summary>
    /// Ahmad 22 December 2026: an employee names the employer and role; the self-employed and a business owner or
    /// investor name the company; someone not employed, retired or a student names no company.
    /// </summary>
    public static EmployerV1 NormaliseEmployer(EmployerV1 employer)
    {
        var status = string.IsNullOrWhiteSpace(employer.Status) ? EmploymentStatuses.Employed : employer.Status.Trim();
        if (!EmploymentStatuses.IsKnown(status))
        {
            throw ServiceProblemException.Invalid("employer.status", $"the employment status is one of {string.Join(", ", EmploymentStatuses.All)}");
        }

        if (!EmploymentStatuses.NamesCompany(status))
        {
            return new EmployerV1(string.Empty, string.Empty, string.Empty, null, status);
        }

        var normalised = new EmployerV1(employer.Organisation?.Trim() ?? string.Empty, employer.Role?.Trim() ?? string.Empty, (employer.Country ?? string.Empty).Trim().ToUpperInvariant(), string.IsNullOrWhiteSpace(employer.RegistrationNumber) ? null : employer.RegistrationNumber.Trim(), status);
        if (normalised.Organisation.Length is < 1 or > 200)
        {
            throw ServiceProblemException.Invalid("employer", "the company name is required (up to 200 characters)");
        }

        if ((EmploymentStatuses.NeedsRole(status) && normalised.Role.Length < 1) || normalised.Role.Length > 100)
        {
            throw ServiceProblemException.Invalid("employer.role", "the role is required for an employee (up to 100 characters)");
        }

        if (normalised.Country.Length != 3 || !normalised.Country.All(char.IsAsciiLetterUpper))
        {
            throw ServiceProblemException.Invalid("employer.country", "the company's country is an ICAO alpha-3 code, for example JAM");
        }

        if (normalised.RegistrationNumber is { Length: > 64 })
        {
            throw ServiceProblemException.Invalid("employer.registrationNumber", "the registration number has up to 64 characters");
        }

        return normalised;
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
    private DraftView ToView(DestinationDraft d, Submission? submission) => new(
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
        d.PrepaidJson is not null,
        d.Status == DraftStatus.Granted ? null : d.DecisionReasonCode,
        d.Status == DraftStatus.Granted || d.DecisionReasonLabelJson is null ? null : JsonSerializer.Deserialize<LocalText>(d.DecisionReasonLabelJson, Outbox.JsonOptions),
        protector.UnprotectOptional(d.DecisionNoteProtected),
        InformationAnswer: protector.UnprotectOptional(d.InformationAnswerProtected) is { } answered ? JsonSerializer.Deserialize<InformationAnswerView>(answered, Outbox.JsonOptions) : null,
        SuspendedUntil: d.SuspendedUntil,
        ReinstatedAt: d.ReinstatedAt is { } at && at > timeProvider.GetUtcNow() - ReinstatedShownFor ? at : null);

    /// <summary>ADR-094: how long the application and the home page say that an approval is valid again.</summary>
    private static readonly TimeSpan ReinstatedShownFor = TimeSpan.FromDays(14);
}
