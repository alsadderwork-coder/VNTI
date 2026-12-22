using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services.Operator;

using Vnti.Infra.Services.Operator;

namespace Vnti.Api.Common.Operator;

/// <summary>
/// ADR-073: forwards each applied provider event to the node it belongs to, signed with that country's secret in the
/// node's own webhook scheme, so the node moves its order and case exactly as with its own provider. Retries every
/// 15 seconds for two days; the node ignores an event it already applied.
/// </summary>
public sealed class OperatorEventForwarder(IServiceScopeFactory scopes, IHttpClientFactory clients, OperatorSettings settings, TimeProvider timeProvider, ILogger<OperatorEventForwarder> logger) : BackgroundService
{
    public const string Client = "operator-forward";
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromDays(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ForwardPendingAsync(stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogWarning(e, "Forwarding payment events failed; will retry.");
            }

            await Task.Delay(TimeSpan.FromSeconds(15), timeProvider, stoppingToken);
        }
    }

    public async Task<int> ForwardPendingAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<ISessionFactory>();
        using var session = factory.OpenSession();
        var since = timeProvider.GetUtcNow() - GiveUpAfter;
        var pending = await session.Query<OperatorPaymentEvent>()
            .Where(e => (e.ForwardStatus < 200 || e.ForwardStatus >= 300) && e.ReceivedAt >= since)
            .OrderBy(e => e.ReceivedAt).Take(50).ToListAsync(cancellationToken);
        var sent = 0;
        foreach (var item in pending)
        {
            using var tx = session.BeginTransaction();
            var payment = await session.GetAsync<OperatorPayment>(item.PaymentId, cancellationToken);
            var country = payment is null ? null : settings.Country(payment.CountryCode);
            if (payment is null || country is null)
            {
                continue;
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, payment.NodeWebhookUrl) { Content = new StringContent(item.Body, Encoding.UTF8, "application/json") };
            request.Headers.Add(OperatorWire.SignatureHeader, OperatorWire.WebhookHeader(country.Secret, timeProvider.GetUtcNow(), item.Body));
            try
            {
                using var response = await clients.CreateClient(Client).SendAsync(request, cancellationToken);
                item.ForwardStatus = (int)response.StatusCode;
            }
            catch (HttpRequestException)
            {
                item.ForwardStatus = 0;
            }

            item.ForwardedAt = timeProvider.GetUtcNow();
            await tx.CommitAsync(cancellationToken);
            if (item.ForwardStatus is >= 200 and < 300)
            {
                sent++;
            }
        }

        return sent;
    }
}
