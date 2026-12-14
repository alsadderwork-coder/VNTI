using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Applications;
using Vnti.Core.Domain.Audit;
using Vnti.Core.Domain.Catalogue;
using Vnti.Core.Domain.Payments;
using Vnti.Core.Services;
using Vnti.Infra.Audit;
using Vnti.Infra.Messaging;
using Vnti.Infra.Persistence;

namespace Vnti.Infra.Services.Node;

public sealed record PaymentWebhook(string EventId, string Type, string CheckoutId, Guid OrderId, decimal Amount, string Currency);

/// <summary>
/// Payment webhooks (FR-PAY). The signature is HMAC-SHA256 over "timestamp.body" with the node's
/// webhook secret, checked in constant time with a five minute tolerance. Each provider event is
/// applied once (its id is the primary key); amount and currency must match the order.
/// </summary>
public sealed class SvcPayments(UnitOfWork unitOfWork, SvcAudit audit, SvcCaseStatus caseStatus, SvcWorkflowRuntime workflow, NodeSettings node, TimeProvider timeProvider)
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

        var order = await session.GetAsync<PaymentOrder>(webhook.OrderId, NHibernate.LockMode.Upgrade, cancellationToken)
            ?? throw ServiceProblemException.NotFound("payment order");
        if (order.ProviderCheckoutId != webhook.CheckoutId)
        {
            throw ServiceProblemException.Invalid("checkout-mismatch", "checkout does not belong to this order");
        }

        await session.SaveAsync(PaymentEvent.Create(webhook.EventId, order.Id, webhook.Type, rawBody, timeProvider.GetUtcNow()), cancellationToken);
        if (order.Status == PaymentStatus.Paid)
        {
            return;
        }

        var application = await session.GetAsync<DestinationApplication>(order.ApplicationId, NHibernate.LockMode.Upgrade, cancellationToken)
            ?? throw ServiceProblemException.NotFound("application");
        switch (webhook.Type)
        {
            case "checkout.completed" when webhook.Amount == order.Amount && string.Equals(webhook.Currency, order.Currency, StringComparison.OrdinalIgnoreCase):
                order.Status = PaymentStatus.Paid;
                order.CompletedAt = timeProvider.GetUtcNow();
                await audit.AppendAsync(session, new AuditEntry(Actor, "payment.completed", AuditOutcomes.Succeeded, TargetType: nameof(PaymentOrder), TargetId: order.Id.ToString(), CorrelationId: application.HubDraftId.ToString()), cancellationToken);
                if (application.Status == ApplicationStatus.AwaitingPayment)
                {
                    await caseStatus.MoveAsync(application, ApplicationStatus.InAssessment, Actor, "fee paid", cancellationToken);
                    var product = await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
                    await workflow.StartAsync(application, product!, cancellationToken);
                }

                break;
            case "checkout.completed":
                await audit.AppendAsync(session, new AuditEntry(Actor, "payment.amount-mismatch", AuditOutcomes.Failed, TargetType: nameof(PaymentOrder), TargetId: order.Id.ToString(), Reason: "paid amount or currency differs from the order"), cancellationToken);
                break;
            case "checkout.failed":
                await audit.AppendAsync(session, new AuditEntry(Actor, "payment.failed", AuditOutcomes.Failed, TargetType: nameof(PaymentOrder), TargetId: order.Id.ToString()), cancellationToken);
                await caseStatus.NotifyHubAsync(application, new StatusExtras(
                    NextAction: "The payment did not go through. Try again.",
                    Quote: JsonSerializer.Deserialize<Core.Services.Messaging.FeeQuote>(order.QuoteJson, Outbox.JsonOptions),
                    CheckoutUrl: order.CheckoutUrl), cancellationToken);
                break;
            default:
                break;
        }
    }

    public async Task<PaymentOrder?> ForApplicationAsync(Guid applicationId, CancellationToken cancellationToken) =>
        await unitOfWork.Session.Query<PaymentOrder>().SingleOrDefaultAsync(o => o.ApplicationId == applicationId, cancellationToken);
}
