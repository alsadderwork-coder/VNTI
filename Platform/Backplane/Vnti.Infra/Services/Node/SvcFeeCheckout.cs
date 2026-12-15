using Vnti.Core.Domain.Applications;
using Vnti.Core.Domain.Catalogue;
using Vnti.Core.Domain.Payments;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Persistence;

namespace Vnti.Infra.Services.Node;

/// <summary>
/// Opens the fee checkout for an application (FR-PAY): at submission, or where the product places the
/// payment activity in its workflow (FR-PAY-012). One payment order per application.
/// </summary>
public sealed class SvcFeeCheckout(
    UnitOfWork unitOfWork,
    SvcCaseStatus caseStatus,
    SvcFeeLedger ledger,
    IPaymentProvider payments,
    NodeSettings node,
    TimeProvider timeProvider)
{
    /// <summary>Prices the application; when a fee is due, opens the checkout and moves the case to AwaitingPayment. Returns the quote.</summary>
    public async Task<FeeQuote> OpenAsync(DestinationApplication application, ProductVersion product, ProductDefinition definition, string actor, CancellationToken cancellationToken)
    {
        var quote = FeeCalculator.Quote(definition, application.Expedited, application.Nationality);
        if (quote.Total <= 0)
        {
            await ledger.RecordExemptionsAsync(application, definition, quote, null, cancellationToken);
            return quote;
        }

        var order = PaymentOrder.Create(Guid.CreateVersion7(), application.Id, quote.Total, quote.Currency, System.Text.Json.JsonSerializer.Serialize(quote, Messaging.Outbox.JsonOptions), timeProvider.GetUtcNow());
        var checkout = await payments.CreateCheckoutAsync(
            new CheckoutRequest(order.Id, quote.Total, quote.Currency, $"{product.Name} ({application.ApplicationNumber})", node.PaymentReturnUrlFor(application.HomeDeployment), new Uri(node.PublicBaseUrl, "/payments/v1/webhook")),
            cancellationToken);
        order.ProviderCheckoutId = checkout.CheckoutId;
        order.CheckoutUrl = checkout.CheckoutUrl.ToString();
        await unitOfWork.Session.SaveAsync(order, cancellationToken);
        await ledger.RecordExemptionsAsync(application, definition, quote, order.Id, cancellationToken);
        await caseStatus.MoveAsync(application, ApplicationStatus.AwaitingPayment, actor, "fee due", cancellationToken, new StatusExtras(
            NextAction: "Pay the application fee",
            Quote: quote,
            CheckoutUrl: order.CheckoutUrl));
        return quote;
    }
}
