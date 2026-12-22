using System.Text.Json;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Payments;
using Vnti.Core.Services.Providers;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Payments;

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
    IPlatformFeeSource platformFee,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Prices the application; when a fee is due, opens the checkout and moves the case to AwaitingPayment. Returns the
    /// quote and whether the traveller must pay now (false when nothing is due or another member collected it, ADR-049).
    /// </summary>
    public async Task<FeeCheckout> OpenAsync(DestinationApplication application, ProductVersion product, ProductDefinition definition, string actor, CancellationToken cancellationToken)
    {
        var quote = FeeCalculator.Quote(definition, application.Expedited, application.Nationality);

        // ADR-032 A4: the operator's platform fee is added by VNTI on top of the destination's lines.
        if (await platformFee.CurrentAsync(cancellationToken) is { } fee)
        {
            (quote, var notApplied) = fee.AddTo(quote, application.Expedited);
            if (notApplied is not null)
            {
                throw new InvalidOperationException(notApplied);
            }
        }

        // ADR-049 decision 4: the first approving country collected this fee; it owes it to this country.
        if (application.PrepaidJson is not null && quote.Total > 0)
        {
            var prepaid = JsonSerializer.Deserialize<PrepaidV1>(application.PrepaidJson, Messaging.Outbox.JsonOptions)!;
            if (string.Equals(prepaid.Currency, quote.Currency, StringComparison.Ordinal) && prepaid.Amount >= quote.Total)
            {
                await ledger.RecordExemptionsAsync(application, definition, quote, null, cancellationToken);
                await ledger.CollectedByMemberAsync(application, definition, quote, prepaid, cancellationToken);
                return new FeeCheckout(quote, false);
            }
        }

        // ADR-049 decision 4: as the first approver, this country also collects the waiting destinations' fees.
        if (application.CollectJson is not null)
        {
            var collect = JsonSerializer.Deserialize<List<CollectV1>>(application.CollectJson, Messaging.Outbox.JsonOptions) ?? [];
            var member = collect.Where(c => c.Charged > 0 && string.Equals(c.ChargedCurrency, quote.Currency, StringComparison.Ordinal))
                .Select(c => new FeeLineQuote($"member-{c.Destination}", $"{c.Destination} {c.ProductCode} fee, collected for {c.Destination}", c.Charged, $"member:{c.Destination}"))
                .ToList();
            if (member.Count > 0)
            {
                quote = new FeeQuote(quote.Currency, [.. quote.Lines, .. member], quote.Total + member.Sum(m => m.Amount));
                application.MemberShare = member.Sum(m => m.Amount);
            }
        }

        if (quote.Total <= 0)
        {
            await ledger.RecordExemptionsAsync(application, definition, quote, null, cancellationToken);
            return new FeeCheckout(quote, false);
        }

        var order = PaymentOrder.Create(Guid.CreateVersion7(), application.Id, quote.Total, quote.Currency, System.Text.Json.JsonSerializer.Serialize(quote, Messaging.Outbox.JsonOptions), timeProvider.GetUtcNow());
        var checkout = await payments.CreateCheckoutAsync(
            new CheckoutRequest(order.Id, quote.Total, quote.Currency, $"{product.Name} ({application.ApplicationNumber})", node.PaymentReturnUrlFor(application.HomeDeployment), new Uri(node.IntegrationBaseUrl, "/payments/v1/webhook"))
            {
                // ADR-073: the lines travel with the checkout so an operator collecting for this country can settle by recipient.
                Lines = quote.Lines.Select(l => new CheckoutLine(l.Code, l.Label, l.Recipient ?? FeeRecipients.Government, l.AccountCode, l.Exempted ? 0 : l.Amount, l.TaxRatePercent)).ToList(),
                Reference = application.ApplicationNumber,
            },
            cancellationToken);
        order.ProviderCheckoutId = checkout.CheckoutId;
        order.CheckoutUrl = checkout.CheckoutUrl.ToString();
        await unitOfWork.Session.SaveAsync(order, cancellationToken);
        await ledger.RecordExemptionsAsync(application, definition, quote, order.Id, cancellationToken);
        await caseStatus.MoveAsync(application, ApplicationStatus.AwaitingPayment, actor, "fee due", cancellationToken, new StatusExtras(
            NextAction: "Pay the application fee",
            Quote: quote,
            CheckoutUrl: order.CheckoutUrl));
        return new FeeCheckout(quote, true);
    }
}

/// <param name="Due">The traveller pays now: a checkout is open and the case waits for payment.</param>
public sealed record FeeCheckout(FeeQuote Quote, bool Due);
