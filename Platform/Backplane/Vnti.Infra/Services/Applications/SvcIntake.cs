using Vnti.Core.Services.Identity;
using System.Security.Cryptography;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Financial;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Services.Workflow;
using Vnti.Infra.Settings;
using Vnti.Infra.Storage;

namespace Vnti.Infra.Services.Applications;

/// <summary>
/// Receives one destination application from the home (ADR-021): checks it against the pinned,
/// published product version, stores the disclosed package encrypted, prices it and either opens a
/// checkout or starts the workflow (where the product places the fee in the workflow, it starts it). Idempotent per home draft.
/// </summary>
public sealed class SvcIntake(
    UnitOfWork unitOfWork,
    SvcCaseStatus caseStatus,
    SvcWorkflowRuntime workflow,
    SvcFeeCheckout fees,
    SvcRiskAssessment risk,
    NodeSettings node,
    NodeAnswerKey answerKey,
    Settings.CountrySettingsCache settings,
    TimeProvider timeProvider,
    DocumentContent documents,
    SvcOwnHistory history)
{
    private const string Actor = "intake";
    private const string NumberAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public async Task ReceiveAsync(SubmissionPackageV1 package, string home, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        if (await session.Query<DestinationApplication>().AnyAsync(a => a.HomeDraftId == package.DraftId, cancellationToken))
        {
            return;
        }

        // ADR-037: answers sealed by the traveller's app or home service are opened here, with this node's key only.
        if (package.SealedAnswers is not null)
        {
            try
            {
                package = answerKey.Open(package);
            }
            catch (Vnti.Contracts.Credentials.CredentialException)
            {
                await caseStatus.NotifyNotAcceptedAsync(package, home, "answers-unreadable", "Your answers could not be opened by this country (its key may have changed). Apply again.", cancellationToken);
                return;
            }
        }

        // ADR-095: the home country's level and note, opened here only. Unreadable is no reason to refuse the traveller.
        package = answerKey.OpenHomeAssessment(package);

        // ADR-033 R3: no application from a home country without a data exchange instrument.
        if (Deployments.CountryOf(home) is { } homeCountry && !string.Equals(homeCountry, node.CountryValue, StringComparison.OrdinalIgnoreCase) && !node.LegalBasis.HasExchangeWith(homeCountry))
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "no-exchange-basis", "This country has no data exchange agreement in force with your home country yet.", cancellationToken);
            return;
        }

        var product = await session.Query<ProductVersion>()
            .SingleOrDefaultAsync(p => p.ProductCode == package.ProductCode && p.VersionNumber == package.ProductVersion, cancellationToken);
        if (product is null || product.Status != ProductVersionStatus.Published || !await Workflow.SvcWorkflowLibrary.IsOfferedAsync(session, product.ProductCode, cancellationToken))
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "product-not-available", "This product version is no longer offered. Start a new application.", cancellationToken);
            return;
        }

        var definition = ProductDefinition.Parse(product.DefinitionJson);
        var publication = definition.ToPublication();

        // ADR-049 decision 1: a home approval is asked by this country's own home service, as the first approval of a submission.
        if (definition.Kind == ProductKinds.HomeApproval && (package.FirstApproval is null || !string.Equals(Deployments.CountryOf(home), node.CountryValue, StringComparison.OrdinalIgnoreCase)))
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "home-approval-only", "This country approves applications of its own citizens only, as their home country.", cancellationToken);
            return;
        }

        // ADR-028, ADR-033 R4: a lanes-only country takes applications for lane enrolment products only.
        if (!node.Programme.TakesApplications && !publication.IsLaneEnrolment)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "not-taking-applications", "This country provides fast-track lanes only and does not take applications.", cancellationToken);
            return;
        }

        // ADR-061 decision 6 (ADR-034): a traveller not yet confirmed in person, as far as this country counts confirmations.
        var preferences = (await settings.GetAsync(cancellationToken)).Body.Applications ?? new Settings.ApplicationPreferences();
        if (PartialVerification.IsPartialFor(package.Applicant, package.Evidence, node.CountryValue, preferences.TrustOtherConfirmations))
        {
            if (!preferences.AcceptPartiallyVerified)
            {
                await caseStatus.NotifyNotAcceptedAsync(package, home, "partially-verified-not-accepted", "This country takes applications only after a member country's border has confirmed you in person at an entry.", cancellationToken);
                return;
            }

            if (publication.IsLaneEnrolment && !node.Programme.PartiallyVerified.FastTrack)
            {
                await caseStatus.NotifyNotAcceptedAsync(package, home, "partially-verified-no-lanes", "Fast-track lane enrolment is available after a member country's border has confirmed you in person at an entry.", cancellationToken);
                return;
            }
        }

        // ADR-033 R1: the application rides on a travel document the product accepts.
        if (!publication.AcceptedTravelDocuments.Contains(package.Document.DocumentType))
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "travel-document-not-accepted", $"This product accepts {string.Join(", ", publication.AcceptedTravelDocuments)} as the travel document.", cancellationToken);
            return;
        }

        // ADR-059: the fields of the form this country set for the applicant's nationality are asked like questions.
        var questions = definition.QuestionsFor(package.Applicant.Nationality);
        var missing = questions.Where(q => q.Required && (!package.Answers.TryGetValue(q.Id, out var a) || string.IsNullOrWhiteSpace(a))).Select(q => q.Label).ToList();
        if (missing.Count > 0)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "answers-missing", $"Missing answers: {string.Join(", ", missing)}", cancellationToken);
            return;
        }

        // ADR-042: a choice answer must be one of the lookup's codes (sealed answers are opened before this point).
        if (Lookup.InvalidChoice(questions, definition.Lookups, package.Answers) is { } invalid)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "answers-invalid", $"Not one of the listed answers: {invalid}", cancellationToken);
            return;
        }

        if (definition.FormFor(package.Applicant.Nationality)?.Layout?.InvalidAnswer(package.Answers) is { } badField)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "answers-invalid", $"Check the answer to {badField}", cancellationToken);
            return;
        }

        if (package.Expedited && !definition.ExpediteAvailable)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "expedite-unavailable", "Expedited processing is not offered for this product.", cancellationToken);
            return;
        }

        // OP item 25: the service takes only applications another country (home or primary) approved first.
        if (definition.FirstApproval == FirstApprovalModes.Required && package.FirstApprovedBy is null)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "first-approval-missing", "This country takes only applications that your home country or your first chosen country approved first.", cancellationToken);
            return;
        }

        if (definition.Identity?.EmployerRequired == true && package.Employer is null)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "employer-missing", "This product needs your employer or sponsoring organisation. Add it to your profile, then apply again.", cancellationToken);
            return;
        }

        if (definition.Identity?.AddressRequired == true && package.Contact is null)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "contact-missing", "This product needs your address and phone. Add them to your profile, then apply again.", cancellationToken);
            return;
        }

        // ADR-040: every required document is there, in a format and size the requirement accepts, and matches its hash.
        // ADR-063 (walkthrough item 12): a type the hosting country withholds is not missing; financial files come where the service takes financial evidence.
        if (AttachmentProblem(definition.Attachments, package.Attachments, package.WithheldAttachments,
                definition.FinancialEvidence is FinancialEvidenceModes.Optional or FinancialEvidenceModes.Required) is { } attachmentProblem)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "attachments-invalid", attachmentProblem, cancellationToken);
            return;
        }

        var now = timeProvider.GetUtcNow();
        var protector = caseStatus.Protector;
        var received = package.Attachments ?? [];
        // ADR-076: the passport photo and the selfie, at most one of each. One that cannot be shown is left out; it never stops the application.
        var photos = (package.Photos ?? []).DistinctBy(p => p.Code).Where(p => FacePhotos.Accept(p, FacePhotos.Passport, FacePhotos.Live) is not null).ToList();
        package = package with
        {
            Attachments = received.Count == 0 ? null : received.Select(a => a with { ContentBase64 = null }).ToList(),
            Photos = photos.Count == 0 ? null : photos.Select(p => p with { ContentBase64 = null }).ToList(),
        };
        var application = DestinationApplication.Create(
            Guid.CreateVersion7(),
            node.CountryValue,
            NewApplicationNumber(now),
            package.SubjectId,
            package.DraftId,
            package.SubmissionId,
            product.Id,
            product.ProductCode,
            product.VersionNumber,
            package.Expedited,
            caseStatus.ProtectPackage(package),
            protector.Lookup(package.Document.Number),
            protector.Protect($"{package.Applicant.GivenNames} {package.Applicant.Surname}"),
            package.Applicant.Nationality,
            now);
        application.Priority = package.Priority;
        application.HomeDeployment = home;
        application.Renewal = package.RenewsApplicationNumber is not null;
        application.FirstApprover = package.FirstApproval?.Kind == "primary";
        application.IdentityLookup = SvcOwnHistory.IdentityLookupOf(protector, package.Applicant);
        application.NameLookup = SvcOwnHistory.NameLookupOf(protector, $"{package.Applicant.GivenNames} {package.Applicant.Surname}");
        application.SurnameLookup = SvcOwnHistory.NameLookupOf(protector, package.Applicant.Surname);
        application.PersonLookup = SvcOwnHistory.PersonLookupOf(protector, package.Document.Number, package.Document.IssuingCountry, package.Applicant.DateOfBirth);

        // ADR-049 decision 4: who pays. Another member may have collected this fee; as the first approver, this country may collect others'.
        if (package.Prepaid is { } prepaid)
        {
            application.PrepaidJson = System.Text.Json.JsonSerializer.Serialize(prepaid, Messaging.Outbox.JsonOptions);
        }

        if (package.FirstApproval?.Collect is { Count: > 0 } collect)
        {
            application.CollectJson = System.Text.Json.JsonSerializer.Serialize(collect, Messaging.Outbox.JsonOptions);
        }

        // ADR-049 decision 5: this country's risk rules run on submission.
        // ADR-063 (walkthrough item 5): with this country's own earlier decisions on the person.
        var intakeFacts = Workflow.SvcWorkflowFacts.Static(application, package);
        foreach (var (key, value) in SvcOwnHistory.Facts(await history.ForAsync(application, cancellationToken)))
        {
            intakeFacts[key] = value;
        }

        await risk.AssessAsync(application, intakeFacts, cancellationToken);
        await session.SaveAsync(application, cancellationToken);
        foreach (var file in received.Concat(photos))
        {
            var attachment = CaseAttachment.Create(Guid.CreateVersion7(), application.Id, file.Code, file.FileName, file.MediaType, file.SizeBytes, file.Sha256, now);
            await documents.SetAsync(attachment, DocumentContent.CaseAttachments, protector.Protect(file.ContentBase64!), cancellationToken);
            await session.SaveAsync(attachment, cancellationToken);
        }

        await caseStatus.RecordInitialAsync(application, Actor, cancellationToken);

        // FR-PAY-012: a product may place the fee in its workflow; the payment activity then opens the checkout.
        if (definition.FeeDue != FeeDueStages.Workflow)
        {
            // ADR-074: the profile host charges the one application fee. For a citizen of a country that is not a member,
            // the primary country hosts the profile, so a free pre-clearance takes the fee of this country's home approval.
            var feeDefinition = definition;
            if (package.FirstApproval?.Kind == "primary" && !definition.TakesPayment
                && await session.Query<ProductVersion>()
                    .Where(v => v.ProductCode == $"{node.CountryValue}-HOME-APPROVAL" && v.Status == ProductVersionStatus.Published)
                    .OrderByDescending(v => v.VersionNumber).FirstOrDefaultAsync(cancellationToken) is { } homeApproval)
            {
                var hostFee = ProductDefinition.Parse(homeApproval.DefinitionJson);
                feeDefinition = definition with { Fees = hostFee.Fees, Currency = hostFee.Currency, PaymentRequired = null, ExpediteAvailable = hostFee.ExpediteAvailable };
            }

            var (quote, due) = await fees.OpenAsync(application, product, feeDefinition, Actor, cancellationToken);
            if (due)
            {
                return;
            }

            await caseStatus.MoveAsync(application, ApplicationStatus.InAssessment, Actor, quote.Total > 0 ? "paid to the first approving country" : "no fee due", cancellationToken, new StatusExtras(Quote: quote));
        }
        else
        {
            await caseStatus.MoveAsync(application, ApplicationStatus.InAssessment, Actor, "fee due later in processing", cancellationToken);
        }

        // FR-PAY-014: the decision target runs from the start of assessment (from payment when the fee comes first).
        if (definition.Targets?.For(application.Expedited) is { } hours)
        {
            DecisionClock.Start(application, now, hours);
        }

        await workflow.StartAsync(application, product, cancellationToken);
    }

    /// <summary>Destination prefix, year and 8 random characters (no ambiguous letters). Never derived from personal data.</summary>
    private string NewApplicationNumber(DateTimeOffset now) =>
        $"{node.CountryValue}-{now.Year}-{RandomNumberGenerator.GetString(NumberAlphabet, 8)}";

    /// <summary>ADR-040: what is wrong with the documents of a package, for the traveller; null when nothing.</summary>
    public static string? AttachmentProblem(IReadOnlyList<AttachmentRequirement>? requirements, IReadOnlyList<AttachmentV1>? files, IReadOnlyList<string>? withheld = null, bool financialFiles = false)
    {
        var sent = files ?? [];
        var asked = (requirements ?? []).ToList();
        // A financial document type the service did not list is accepted as the hosting country's financial file.
        if (financialFiles)
        {
            asked.AddRange(sent.Where(f => FinancialAttachmentCodes.All.Contains(f.Code) && !asked.Any(r => r.Code == f.Code))
                .Select(f => new AttachmentRequirement(f.Code, LocalText.Of(("en", f.Code)), null, false, FinancialAttachmentCodes.MediaTypes, FinancialAttachmentCodes.MaxBytes / 1024)).DistinctBy(r => r.Code));
        }

        if (asked.Where(r => r.Required && !sent.Any(f => f.Code == r.Code) && !(withheld ?? []).Contains(r.Code)).Select(r => r.Label.For(null)).ToList() is { Count: > 0 } missing)
        {
            return $"Missing documents: {string.Join(", ", missing)}";
        }

        foreach (var file in sent)
        {
            var requirement = asked.FirstOrDefault(r => r.Code == file.Code);
            if (requirement is null || sent.Count(f => f.Code == file.Code) > 1)
            {
                return $"Document '{file.Code}' was not asked for, or was sent twice.";
            }

            byte[] content;
            try
            {
                content = Convert.FromBase64String(file.ContentBase64 ?? string.Empty);
            }
            catch (FormatException)
            {
                return $"Document '{requirement.Label.For(null)}' could not be read.";
            }

            if (content.Length == 0 || content.Length != file.SizeBytes || content.Length > requirement.MaxSizeKb * 1024 || !requirement.AcceptedMediaTypes.Contains(file.MediaType)
                || !string.Equals(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(content)), file.Sha256, StringComparison.Ordinal))
            {
                return $"Document '{requirement.Label.For(null)}' is not in an accepted format or size, or was damaged on the way.";
            }
        }

        return null;
    }
}
