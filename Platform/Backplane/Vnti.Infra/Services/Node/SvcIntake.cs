using System.Security.Cryptography;
using NHibernate.Linq;
using Vnti.Core.Domain.Applications;
using Vnti.Core.Domain.Catalogue;
using Vnti.Core.Domain.Payments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Persistence;

namespace Vnti.Infra.Services.Node;

/// <summary>
/// Receives one destination application from the hub (ADR-021): checks it against the pinned,
/// published product version, stores the disclosed package encrypted, prices it and either opens a
/// checkout or starts the workflow. Idempotent per hub draft.
/// </summary>
public sealed class SvcIntake(
    UnitOfWork unitOfWork,
    SvcCaseStatus caseStatus,
    SvcWorkflowRuntime workflow,
    IPaymentProvider payments,
    NodeSettings node,
    TimeProvider timeProvider)
{
    private const string Actor = "intake";
    private const string NumberAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public async Task ReceiveAsync(SubmissionPackageV1 package, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        if (await session.Query<DestinationApplication>().AnyAsync(a => a.HubDraftId == package.DraftId, cancellationToken))
        {
            return;
        }

        var product = await session.Query<ProductVersion>()
            .SingleOrDefaultAsync(p => p.ProductCode == package.ProductCode && p.VersionNumber == package.ProductVersion, cancellationToken);
        if (product is null || product.Status != ProductVersionStatus.Published)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, "product-not-available", "This product version is no longer offered. Start a new application.", cancellationToken);
            return;
        }

        var definition = ProductDefinition.Parse(product.DefinitionJson);
        var missing = definition.Questions.Where(q => q.Required && (!package.Answers.TryGetValue(q.Id, out var a) || string.IsNullOrWhiteSpace(a))).Select(q => q.Label).ToList();
        if (missing.Count > 0)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, "answers-missing", $"Missing answers: {string.Join(", ", missing)}", cancellationToken);
            return;
        }

        if (package.Expedited && !definition.ExpediteAvailable)
        {
            await caseStatus.NotifyNotAcceptedAsync(package, "expedite-unavailable", "Expedited processing is not offered for this product.", cancellationToken);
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
        await session.SaveAsync(application, cancellationToken);
        await caseStatus.RecordInitialAsync(application, Actor, cancellationToken);

        var quote = FeeCalculator.Quote(definition, package.Expedited);
        if (quote.Total > 0)
        {
            var order = PaymentOrder.Create(Guid.CreateVersion7(), application.Id, quote.Total, quote.Currency, System.Text.Json.JsonSerializer.Serialize(quote, Messaging.Outbox.JsonOptions), now);
            var checkout = await payments.CreateCheckoutAsync(
                new CheckoutRequest(order.Id, quote.Total, quote.Currency, $"{product.Name} ({application.ApplicationNumber})", node.PaymentReturnUrl, new Uri(node.PublicBaseUrl, "/payments/v1/webhook")),
                cancellationToken);
            order.ProviderCheckoutId = checkout.CheckoutId;
            order.CheckoutUrl = checkout.CheckoutUrl.ToString();
            await session.SaveAsync(order, cancellationToken);
            await caseStatus.MoveAsync(application, ApplicationStatus.AwaitingPayment, Actor, "fee due", cancellationToken, new StatusExtras(
                NextAction: "Pay the application fee",
                Quote: quote,
                CheckoutUrl: order.CheckoutUrl));
            return;
        }

        await caseStatus.MoveAsync(application, ApplicationStatus.InAssessment, Actor, "no fee due", cancellationToken, new StatusExtras(Quote: quote));
        await workflow.StartAsync(application, product, cancellationToken);
    }

    /// <summary>Destination prefix, year and 8 random characters (no ambiguous letters). Never derived from personal data.</summary>
    private string NewApplicationNumber(DateTimeOffset now) =>
        $"{node.CountryValue}-{now.Year}-{RandomNumberGenerator.GetString(NumberAlphabet, 8)}";
}
