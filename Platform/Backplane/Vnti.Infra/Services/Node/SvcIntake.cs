using System.Security.Cryptography;
using NHibernate.Linq;
using Vnti.Core.Domain.Applications;
using Vnti.Core.Domain.Catalogue;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Persistence;

namespace Vnti.Infra.Services.Node;

/// <summary>
/// Receives one destination application from the hub (ADR-021): checks it against the pinned,
/// published product version, stores the disclosed package encrypted, prices it and either opens a
/// checkout or starts the workflow (where the product places the fee in the workflow, it starts it). Idempotent per hub draft.
/// </summary>
public sealed class SvcIntake(
    UnitOfWork unitOfWork,
    SvcCaseStatus caseStatus,
    SvcWorkflowRuntime workflow,
    SvcFeeCheckout fees,
    NodeSettings node,
    TimeProvider timeProvider)
{
    private const string Actor = "intake";
    private const string NumberAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public async Task ReceiveAsync(SubmissionPackageV1 package, string home, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        if (await session.Query<DestinationApplication>().AnyAsync(a => a.HubDraftId == package.DraftId, cancellationToken))
        {
            return;
        }

        // ADR-028: a lanes-only country honours fast-track lanes but takes no applications.
        if (!node.Programme.TakesApplications)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "not-taking-applications", "This country provides fast-track lanes only and does not take applications.", cancellationToken);
            return;
        }

        var product = await session.Query<ProductVersion>()
            .SingleOrDefaultAsync(p => p.ProductCode == package.ProductCode && p.VersionNumber == package.ProductVersion, cancellationToken);
        if (product is null || product.Status != ProductVersionStatus.Published)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "product-not-available", "This product version is no longer offered. Start a new application.", cancellationToken);
            return;
        }

        var definition = ProductDefinition.Parse(product.DefinitionJson);
        var missing = definition.Questions.Where(q => q.Required && (!package.Answers.TryGetValue(q.Id, out var a) || string.IsNullOrWhiteSpace(a))).Select(q => q.Label).ToList();
        if (missing.Count > 0)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "answers-missing", $"Missing answers: {string.Join(", ", missing)}", cancellationToken);
            return;
        }

        if (package.Expedited && !definition.ExpediteAvailable)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "expedite-unavailable", "Expedited processing is not offered for this product.", cancellationToken);
            return;
        }

        if (definition.HomeAttestation == HomeAttestationModes.Required && package.HomeAttestation is null)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "home-attestation-missing", "This product needs an attestation from your home country. Ask for it in your profile, then apply again.", cancellationToken);
            return;
        }

        if (definition.Identity?.EmployerRequired == true && package.Employer is null)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, home, "employer-missing", "This product needs your employer or sponsoring organisation. Add it to your profile, then apply again.", cancellationToken);
            return;
        }

        var now = timeProvider.GetUtcNow();
        var protector = caseStatus.Protector;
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
        await session.SaveAsync(application, cancellationToken);
        await caseStatus.RecordInitialAsync(application, Actor, cancellationToken);

        // FR-PAY-012: a product may place the fee in its workflow; the payment activity then opens the checkout.
        if (definition.FeeDue != FeeDueStages.Workflow)
        {
            var quote = await fees.OpenAsync(application, product, definition, Actor, cancellationToken);
            if (quote.Total > 0)
            {
                return;
            }

            await caseStatus.MoveAsync(application, ApplicationStatus.InAssessment, Actor, "no fee due", cancellationToken, new StatusExtras(Quote: quote));
        }
        else
        {
            await caseStatus.MoveAsync(application, ApplicationStatus.InAssessment, Actor, "fee due later in processing", cancellationToken);
        }

        // FR-PAY-014: the decision target runs from the start of assessment (from payment when the fee comes first).
        if (definition.Targets?.For(application.Expedited) is { } hours)
        {
            application.DecisionDueAt = now.AddHours(hours);
        }

        await workflow.StartAsync(application, product, cancellationToken);
    }

    /// <summary>Destination prefix, year and 8 random characters (no ambiguous letters). Never derived from personal data.</summary>
    private string NewApplicationNumber(DateTimeOffset now) =>
        $"{node.CountryValue}-{now.Year}-{RandomNumberGenerator.GetString(NumberAlphabet, 8)}";
}
