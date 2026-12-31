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
public sealed class SvcPayments(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, SvcWorkflowRuntime workflow, SvcFeeLedger ledger, NodeSettings node, TimeProvider timeProvider, Trips.SvcEntryRights entryRights)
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
                // Money taken twice is settled by the payment provider, outside VNTI (ADR-084); the trail shows it.
                await AuditAsync(session, "payment.repeated", AuditOutcomes.Failed, order, correlation, $"paid again in {order.Status}", cancellationToken);
                break;
            case PaymentEvents.CheckoutCompleted when webhook.Amount == order.Amount && string.Equals(webhook.Currency, order.Currency, StringComparison.OrdinalIgnoreCase):
                order.Status = PaymentStatus.Paid;
                order.CompletedAt = timeProvider.GetUtcNow();
                await AuditAsync(session, "payment.completed", AuditOutcomes.Succeeded, order, correlation, null, cancellationToken);
                await ledger.CollectedAsync(order, definition, webhook.EventId, cancellationToken);
                if (application.Status == ApplicationStatus.AwaitingPayment)
                {
                    await StartPaidAsync(application, order, product, definition, "fee paid", cancellationToken);
                }
                else if (application is { Status: ApplicationStatus.Withdrawn, Discarded: true })
                {
                    // ADR-084: the traveller's service brings it back, unless the traveller already has another application.
                    await AuditAsync(session, "payment.after-discard", AuditOutcomes.Succeeded, order, correlation, "paid after the traveller discarded the application", cancellationToken);
                    await caseStatus.NotifyHomeAsync(application, new StatusExtras(PaidAfterDiscard: true), cancellationToken);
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
            case PaymentEvents.DisputeOpened or PaymentEvents.DisputeWon or PaymentEvents.DisputeLost
                when PaymentLifecycle.AfterDispute(order.Status, webhook.Type) is { } disputed:
                if (disputed == PaymentStatus.ChargedBack)
                {
                    await ledger.ChargedBackAsync(order, definition, order.Amount, webhook.EventId, cancellationToken);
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

    /// <summary>ADR-084: work starts on an application that was paid after it was discarded.</summary>
    public async Task ReinstateAsync(Guid draftId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var id = await session.Query<DestinationApplication>().Where(a => a.HomeDraftId == draftId).Select(a => (Guid?)a.Id).SingleOrDefaultAsync(cancellationToken);
        var application = id is null ? null : await session.GetAsync<DestinationApplication>(id.Value, global::NHibernate.LockMode.Upgrade, cancellationToken);
        if (application is not { Status: ApplicationStatus.Withdrawn, Discarded: true, ContentRedactedAt: null }
            || await ForApplicationAsync(application.Id, cancellationToken) is not { Status: PaymentStatus.Paid } order)
        {
            return;
        }

        var product = await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
        application.Discarded = false;
        application.DecidedAt = null;
        await workflow.ReopenWaitsAsync(application.Id, cancellationToken);
        await StartPaidAsync(application, order, product, Core.Services.Catalogue.ProductDefinition.Parse(product.DefinitionJson), "paid after the traveller discarded it; open again", cancellationToken);
    }

    private async Task StartPaidAsync(DestinationApplication application, PaymentOrder order, ProductVersion product, Core.Services.Catalogue.ProductDefinition definition, string reason, CancellationToken cancellationToken)
    {
        await caseStatus.MoveAsync(application, ApplicationStatus.InAssessment, Actor, reason, cancellationToken);
        if (application.DecisionDueAt is null && definition.Targets?.For(application.Expedited) is { } hours)
        {
            Core.Services.Applications.DecisionClock.Start(application, order.CompletedAt!.Value, hours);
        }

        // FR-PAY-012: where the fee falls due inside the workflow, the waiting run resumes; otherwise the run starts now.
        if (!await workflow.SignalAsync(application.Id, Core.Services.Catalogue.SystemEvents.PaymentConfirmed, Actor, system: true, cancellationToken))
        {
            await workflow.StartAsync(application, product, cancellationToken);
        }
    }

    /// <summary>
    /// ADR-074: an order that buys an entry right. Paid moves the right to its eVisa application; failed or cancelled
    /// asks the traveller to pay again. Disputes fall through to the common handling (returns false).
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

    private Task AuditAsync(global::NHibernate.ISession session, string action, string outcome, PaymentOrder order, string correlation, string? reason, CancellationToken cancellationToken) =>
        audit.AppendAsync(session, new AuditEntry(Actor, action, outcome, TargetType: nameof(PaymentOrder), TargetId: order.Id.ToString(), Reason: reason, CorrelationId: correlation), cancellationToken);

    public async Task<PaymentOrder?> ForApplicationAsync(Guid applicationId, CancellationToken cancellationToken) =>
        await unitOfWork.Session.Query<PaymentOrder>().SingleOrDefaultAsync(o => o.ApplicationId == applicationId && o.EntryRightId == null, cancellationToken);
}
