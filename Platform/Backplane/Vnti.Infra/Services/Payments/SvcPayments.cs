using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Payments;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Services.Workflow;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Payments;

public sealed record PaymentWebhook(string EventId, string Type, string CheckoutId, Guid OrderId, decimal Amount, string Currency);

/// <summary>
/// Payment webhooks (FR-PAY). The signature is HMAC-SHA256 over "timestamp.body" with the node's
/// webhook secret, checked in constant time with a five minute tolerance. Each provider event is
/// applied once (its id is the primary key); amount and currency must match the order.
/// </summary>
public sealed class SvcPayments(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, SvcWorkflowRuntime workflow, SvcFeeLedger ledger, IPaymentProvider payments, NodeSettings node, TimeProvider timeProvider, Trips.SvcEntryRights entryRights)
{
    public const string SignatureHeader = "X-Vnti-Signature";
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);
    private const string Actor = "payments";

    public bool VerifySignature(string? header, string body)
    {
        if (string.IsNullOrEmpty(header))
        {
            return false;
        }

        var parts = header.Split(',').Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);
        if (!parts.TryGetValue("t", out var timestamp) || !parts.TryGetValue("v1", out var signature)
            || !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            return false;
        }

        var age = timeProvider.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(seconds);
        if (age.Duration() > Tolerance)
        {
            return false;
        }

        var expected = Sign(node.PaymentWebhookSecret, timestamp, body);
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature));
    }

    public static string Sign(string secret, string timestamp, string body) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")));

    public async Task ApplyAsync(PaymentWebhook webhook, string rawBody, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        if (await session.GetAsync<PaymentEvent>(webhook.EventId, cancellationToken) is not null)
        {
            return;
        }

        var order = await session.GetAsync<PaymentOrder>(webhook.OrderId, global::NHibernate.LockMode.Upgrade, cancellationToken)
            ?? throw ServiceProblemException.NotFound("payment order");
        if (order.ProviderCheckoutId != webhook.CheckoutId)
        {
            throw ServiceProblemException.Invalid("checkout-mismatch", "checkout does not belong to this order");
        }

        await session.SaveAsync(PaymentEvent.Create(webhook.EventId, order.Id, webhook.Type, rawBody, timeProvider.GetUtcNow()), cancellationToken);
        if (order.EntryRightId is not null && await ApplyEntryRightAsync(order, webhook, cancellationToken))
        {
            return;
        }

        var application = await session.GetAsync<DestinationApplication>(order.ApplicationId, global::NHibernate.LockMode.Upgrade, cancellationToken)
            ?? throw ServiceProblemException.NotFound("application");
        var correlation = application.HomeDraftId.ToString();
        var product = await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
        var definition = Core.Services.Catalogue.ProductDefinition.Parse(product.DefinitionJson);
        switch (webhook.Type)
        {
            case PaymentEvents.CheckoutCompleted when PaymentLifecycle.AfterCheckout(order.Status, webhook.Type) is null:
                break;
            case PaymentEvents.CheckoutCompleted when webhook.Amount == order.Amount && string.Equals(webhook.Currency, order.Currency, StringComparison.OrdinalIgnoreCase):
                order.Status = PaymentStatus.Paid;
                order.CompletedAt = timeProvider.GetUtcNow();
                await AuditAsync(session, "payment.completed", AuditOutcomes.Succeeded, order, correlation, null, cancellationToken);
                await ledger.CollectedAsync(order, definition, webhook.EventId, cancellationToken);
                if (application.Status == ApplicationStatus.AwaitingPayment)
                {
                    await caseStatus.MoveAsync(application, ApplicationStatus.InAssessment, Actor, "fee paid", cancellationToken);
                    if (application.DecisionDueAt is null && definition.Targets?.For(application.Expedited) is { } hours)
                    {
                        application.DecisionDueAt = order.CompletedAt!.Value.AddHours(hours);
                    }

                    // FR-PAY-012: where the fee falls due inside the workflow, the waiting run resumes; otherwise the run starts now.
                    if (!await workflow.SignalAsync(application.Id, Core.Services.Catalogue.SystemEvents.PaymentConfirmed, Actor, system: true, cancellationToken))
                    {
                        await workflow.StartAsync(application, product, cancellationToken);
                    }
                }

                break;
            case PaymentEvents.CheckoutCompleted:
                await AuditAsync(session, "payment.amount-mismatch", AuditOutcomes.Failed, order, correlation, "paid amount or currency differs from the order", cancellationToken);
                break;
            case PaymentEvents.CheckoutFailed or PaymentEvents.CheckoutCancelled when PaymentLifecycle.AfterCheckout(order.Status, webhook.Type) is { } next:
                order.Status = next;
                await AuditAsync(session, webhook.Type == PaymentEvents.CheckoutFailed ? "payment.failed" : "payment.cancelled", AuditOutcomes.Failed, order, correlation, null, cancellationToken);
                await caseStatus.NotifyHomeAsync(application, new StatusExtras(
                    NextAction: "The payment did not go through. Try again.",
                    Quote: JsonSerializer.Deserialize<Core.Services.Messaging.FeeQuote>(order.QuoteJson, Outbox.JsonOptions),
                    CheckoutUrl: order.CheckoutUrl), cancellationToken);
                break;
            case PaymentEvents.RefundSucceeded when webhook.Amount > 0 && order.RefundedAmount + webhook.Amount <= order.Amount
                && string.Equals(webhook.Currency, order.Currency, StringComparison.OrdinalIgnoreCase):
                order.RefundedAmount += webhook.Amount;
                order.RefundRequestedAmount = Math.Max(order.RefundRequestedAmount, order.RefundedAmount);
                if (order.Status != PaymentStatus.Disputed)
                {
                    order.Status = PaymentLifecycle.AfterRefund(order.Amount, order.RefundedAmount);
                }

                await AuditAsync(session, "payment.refunded", AuditOutcomes.Succeeded, order, correlation, $"{webhook.Amount} {order.Currency}", cancellationToken);
                // ADR-049: the refund of the share collected for other countries comes off their lines only.
                var memberRefund = application.MemberShareRefundedAt is not null && application.MemberShare == webhook.Amount;
                await ledger.RefundedAsync(order, definition, webhook.Amount, webhook.EventId, cancellationToken, memberRefund ? l => l.Recipient?.StartsWith("member:", StringComparison.Ordinal) == true : null);
                break;
            case PaymentEvents.RefundSucceeded:
                await AuditAsync(session, "payment.refund-mismatch", AuditOutcomes.Failed, order, correlation, "refund amount or currency does not fit the order", cancellationToken);
                break;
            case PaymentEvents.RefundFailed:
                order.RefundRequestedAmount = Math.Max(order.RefundedAmount, order.RefundRequestedAmount - webhook.Amount);
                await AuditAsync(session, "payment.refund-failed", AuditOutcomes.Failed, order, correlation, $"{webhook.Amount} {order.Currency}", cancellationToken);
                break;
            case PaymentEvents.DisputeOpened or PaymentEvents.DisputeWon or PaymentEvents.DisputeLost
                when PaymentLifecycle.AfterDispute(order.Status, webhook.Type, order.Amount, order.RefundedAmount) is { } disputed:
                if (disputed == PaymentStatus.ChargedBack)
                {
                    await ledger.ChargedBackAsync(order, definition, order.Amount - order.RefundedAmount, webhook.EventId, cancellationToken);
                }

                order.Status = disputed;
                // A dispute or chargeback is recorded for the destination's finance team; it does not change
                // the application or the authorisation on its own (hand-over A17).
                await AuditAsync(session, $"payment.{webhook.Type}", AuditOutcomes.Succeeded, order, correlation, null, cancellationToken);
                break;
            default:
                await AuditAsync(session, "payment.event-ignored", AuditOutcomes.Failed, order, correlation, $"{webhook.Type} in {order.Status}", cancellationToken);
                break;
        }
    }

    /// <summary>
    /// ADR-074: an order that buys an entry right. Paid moves the right to its eVisa application; failed or cancelled
    /// asks the traveller to pay again. Refunds and disputes fall through to the common handling (returns false).
    /// </summary>
    private async Task<bool> ApplyEntryRightAsync(PaymentOrder order, PaymentWebhook webhook, CancellationToken cancellationToken)
    {
        var rights = entryRights;
        switch (webhook.Type)
        {
            case PaymentEvents.CheckoutCompleted when PaymentLifecycle.AfterCheckout(order.Status, webhook.Type) is null:
                return true;
            case PaymentEvents.CheckoutCompleted when webhook.Amount == order.Amount && string.Equals(webhook.Currency, order.Currency, StringComparison.OrdinalIgnoreCase):
                order.Status = PaymentStatus.Paid;
                order.CompletedAt = timeProvider.GetUtcNow();
                await AuditAsync(unitOfWork.Session, "payment.completed", AuditOutcomes.Succeeded, order, order.EntryRightId!.Value.ToString(), "entry right", cancellationToken);
                await rights.PaidAsync(order, cancellationToken);
                return true;
            case PaymentEvents.CheckoutFailed or PaymentEvents.CheckoutCancelled when PaymentLifecycle.AfterCheckout(order.Status, webhook.Type) is { } next:
                order.Status = next;
                await AuditAsync(unitOfWork.Session, webhook.Type == PaymentEvents.CheckoutFailed ? "payment.failed" : "payment.cancelled", AuditOutcomes.Failed, order, order.EntryRightId!.Value.ToString(), "entry right", cancellationToken);
                await rights.PaymentFailedAsync(order, cancellationToken);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// A supervisor asks the provider to refund part or all of a settled payment (FR-PAY-006). The refund
    /// counts as requested at once, so two requests cannot together exceed the amount paid; the provider's
    /// webhook then confirms or fails it.
    /// </summary>
    public async Task<PaymentOrder> RequestRefundAsync(Guid applicationId, decimal amount, string reason, string actor, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw ServiceProblemException.Invalid("reason", "a reason is required");
        }

        var session = unitOfWork.Session;

        // The provider's webhook may be changing this order right now. The first read of the order takes the lock, so the
        // request waits for the webhook and then sees what it wrote; locking an order already read checks the version that
        // was read, and a webhook in between would fail a correct request as a concurrent change.
        var orderId = await session.Query<PaymentOrder>().Where(o => o.ApplicationId == applicationId && o.EntryRightId == null).Select(o => (Guid?)o.Id).SingleOrDefaultAsync(cancellationToken)
            ?? throw ServiceProblemException.NotFound("payment order");
        var order = await session.GetAsync<PaymentOrder>(orderId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (!PaymentLifecycle.CanRefund(order.Status) || order.ProviderCheckoutId is null)
        {
            throw ServiceProblemException.Conflict("not-refundable", $"a payment in {order.Status} cannot be refunded");
        }

        var refundable = PaymentLifecycle.Refundable(order.Amount, order.RefundRequestedAmount);
        if (amount <= 0 || amount > refundable || decimal.Round(amount, 2) != amount)
        {
            throw ServiceProblemException.Invalid("amount", $"refund between 0.01 and {refundable:0.00} {order.Currency}");
        }

        order.RefundRequestedAmount += amount;
        var reference = await payments.RefundAsync(new RefundRequest(order.ProviderCheckoutId, amount, order.Currency, $"{order.Id:N}-{Guid.CreateVersion7():N}"), cancellationToken);
        await audit.AppendAsync(session, new AuditEntry(actor, "payment.refund-requested", AuditOutcomes.Succeeded, TargetType: nameof(PaymentOrder), TargetId: order.Id.ToString(), Reason: $"{amount} {order.Currency}, {reference}: {reason.Trim()}"), cancellationToken);
        return order;
    }

    /// <summary>ADR-049 decision 4: cases this country approved first and did not approve, whose collected share for other countries is not refunded yet.</summary>
    public async Task<IReadOnlyList<Guid>> DueMemberShareRefundsAsync(CancellationToken cancellationToken) =>
        await unitOfWork.Session.Query<DestinationApplication>()
            .Where(a => a.MemberShare > 0 && a.MemberShareRefundedAt == null && (a.Status == ApplicationStatus.Refused || a.Status == ApplicationStatus.Withdrawn || a.Status == ApplicationStatus.UnderReconsideration))
            .OrderBy(a => a.UpdatedAt)
            .Select(a => a.Id)
            .Take(100)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Refunds the share collected for the destinations that were never sent the application (ADR-049). A refusal under
    /// reconsideration is refunded too: if it is granted later, the destinations then ask for their own payment.
    /// </summary>
    public async Task RefundMemberShareAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.GetAsync<DestinationApplication>(applicationId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (application is not { MemberShare: > 0, MemberShareRefundedAt: null })
        {
            return;
        }

        var order = await ForApplicationAsync(applicationId, cancellationToken);
        application.MemberShareRefundedAt = timeProvider.GetUtcNow();
        if (order is null || !PaymentLifecycle.CanRefund(order.Status) || order.ProviderCheckoutId is null)
        {
            // Never paid (or already refunded in full): nothing was collected for the other countries.
            await audit.AppendAsync(session, new AuditEntry(Actor, "payment.member-share-not-refunded", AuditOutcomes.Succeeded, TargetType: nameof(DestinationApplication), TargetId: application.Id.ToString(), Reason: order is null ? "no payment" : $"payment {order.Status}"), cancellationToken);
            return;
        }

        var amount = Math.Min(application.MemberShare!.Value, PaymentLifecycle.Refundable(order.Amount, order.RefundRequestedAmount));
        if (amount > 0)
        {
            application.MemberShare = amount;
            await RequestRefundAsync(applicationId, amount, "not approved: the fees collected for the other countries are returned", Actor, cancellationToken);
        }
    }

    /// <summary>ADR-083: applications the traveller discarded unpaid, for which a payment arrived all the same (a second tab, a late confirmation).</summary>
    public async Task<IReadOnlyList<Guid>> DueDiscardRefundsAsync(CancellationToken cancellationToken)
    {
        var orders = unitOfWork.Session.Query<PaymentOrder>();
        return await unitOfWork.Session.Query<DestinationApplication>()
            .Where(a => a.Discarded && orders.Any(o => o.ApplicationId == a.Id && o.EntryRightId == null && o.Status == PaymentStatus.Paid && o.ProviderCheckoutId != null && o.RefundRequestedAmount == 0))
            .OrderBy(a => a.UpdatedAt)
            .Select(a => a.Id)
            .Take(100)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Returns the whole payment of a discarded application.</summary>
    public async Task RefundDiscardedAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        if (await ForApplicationAsync(applicationId, cancellationToken) is { } order && PaymentLifecycle.CanRefund(order.Status) && PaymentLifecycle.Refundable(order.Amount, order.RefundRequestedAmount) is > 0 and var amount)
        {
            await RequestRefundAsync(applicationId, amount, "the traveller had discarded the application before it was paid", Actor, cancellationToken);
        }
    }

    private Task AuditAsync(global::NHibernate.ISession session, string action, string outcome, PaymentOrder order, string correlation, string? reason, CancellationToken cancellationToken) =>
        audit.AppendAsync(session, new AuditEntry(Actor, action, outcome, TargetType: nameof(PaymentOrder), TargetId: order.Id.ToString(), Reason: reason, CorrelationId: correlation), cancellationToken);

    public async Task<PaymentOrder?> ForApplicationAsync(Guid applicationId, CancellationToken cancellationToken) =>
        await unitOfWork.Session.Query<PaymentOrder>().SingleOrDefaultAsync(o => o.ApplicationId == applicationId && o.EntryRightId == null, cancellationToken);
}
