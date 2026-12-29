using System.Text.Json;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Movement;
using Vnti.Core.Domain.Common;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Trips;

/// <summary>A destination's entry right as its officers and its trip workflow see it (ADR-074).</summary>
public sealed record EntryRightView(Guid Id, string Number, string TypeCode, string Status, decimal Amount, string Currency, string? EvisaReference,
    int? EntriesAllowed, int EntriesUsed, int StayDays, DateTimeOffset? IssuedAt, DateTimeOffset? ValidUntil, string? LastError, DateTimeOffset CreatedAt);

/// <summary>
/// ADR-074: entry rights a destination sells at trip time to nationalities that need a visa. The node prices the type
/// from its current published service, opens the checkout with its own collection mode (its merchant or the operator,
/// ADR-073), and once paid asks its own eVisa system to issue the visa through the national authorisation port
/// (ADR-033 R2). A failure of the eVisa system is retried with backoff; the fee is never refunded by VNTI.
/// Border entries count against the right; when its entries or its validity run out it is closed.
/// </summary>
public sealed class SvcEntryRights(
    UnitOfWork unitOfWork,
    SvcAudit audit,
    SvcCaseStatus caseStatus,
    IPaymentProvider payments,
    INationalAuthorisationProvider national,
    NodeSettings node,
    TimeProvider timeProvider)
{
    public const string Actor = "entry-rights";
    private const int Batch = 50;

    /// <summary>The traveller's home service asks for an entry right of one type under a granted application.</summary>
    public async Task RequestAsync(string sender, EntryRightRequestedV1 request, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var application = await session.Query<DestinationApplication>().SingleOrDefaultAsync(a => a.HomeDraftId == request.DraftId, cancellationToken);
        if (application is null || application.HomeDeployment != sender)
        {
            throw new InvalidOperationException($"{sender} may not ask for an entry right under draft {request.DraftId}.");
        }

        var now = timeProvider.GetUtcNow();
        if (await session.GetAsync<EntryRight>(request.EntryRightId, cancellationToken) is not null)
        {
            return; // a redelivered request
        }

        var authorisation = await session.Query<Authorisation>().Where(a => a.ApplicationId == application.Id && a.Status == AuthorisationStatus.Active).OrderByDescending(a => a.IssuedAt).FirstOrDefaultAsync(cancellationToken);
        var definition = await CurrentDefinitionAsync(application, cancellationToken);
        var type = EntryTypeDefinition.For(definition?.EntryTypes, application.Nationality).FirstOrDefault(t => t.Code == request.TypeCode);
        var refusal = authorisation is null || authorisation.ValidUntil <= now ? "the pre-clearance is not active"
            : definition is null ? "the service is no longer published"
            : type is null ? $"entry type '{request.TypeCode}' is not offered to {application.Nationality} nationals"
            : await session.Query<EntryRight>().AnyAsync(r => r.ApplicationId == application.Id && r.TypeCode == type.Code
                && (r.Status == EntryRightStatuses.PaymentRequired || r.Status == EntryRightStatuses.Applying || (r.Status == EntryRightStatuses.Issued && (r.ValidUntil == null || r.ValidUntil > now))), cancellationToken)
                ? "an entry right of this type is already open"
                : null;

        // The end of the id is random; its start is the time, so two rights of the same minute would get one number.
        var number = $"{node.CountryValue}-EV-{request.EntryRightId.ToString("N")[^10..].ToUpperInvariant()}";
        var right = EntryRight.Create(request.EntryRightId, application.Id, application.HomeDraftId, application.HomeDeployment, number, request.TypeCode,
            application.Nationality, type?.Fee ?? 0, definition?.Currency ?? "XXX", type?.Entries, type?.StayDays ?? 30, refusal is null ? EntryRightStatuses.PaymentRequired : EntryRightStatuses.Refused, now);
        if (refusal is not null)
        {
            right.LastError = refusal;
            await session.SaveAsync(right, cancellationToken);
            await AuditAsync(session, "entry-right.refused", AuditOutcomes.Failed, right, refusal, cancellationToken);
            await ReportAsync(right, null, refusal, cancellationToken);
            return;
        }

        await session.SaveAsync(right, cancellationToken);
        var label = type!.Label.TryGetValue(definition!.ContentLanguage, out var l) ? l : type.Code;
        var quote = new FeeQuote(definition.Currency, [new FeeLineQuote($"entry-{type.Code}", label, type.Fee, FeeRecipients.Government)], type.Fee);
        if (type.Fee <= 0)
        {
            await StartApplyingAsync(right, now, cancellationToken);
            return;
        }

        var order = PaymentOrder.Create(Guid.CreateVersion7(), application.Id, quote.Total, quote.Currency, JsonSerializer.Serialize(quote, Outbox.JsonOptions), now);
        order.EntryRightId = right.Id;
        var checkout = await payments.CreateCheckoutAsync(
            new CheckoutRequest(order.Id, quote.Total, quote.Currency, $"{label} ({right.Number})", node.TripsReturnUrlFor(application.HomeDeployment), new Uri(node.IntegrationBaseUrl, "/payments/v1/webhook"))
            {
                Lines = [new CheckoutLine(quote.Lines[0].Code, label, FeeRecipients.Government, null, type.Fee, null)],
                Reference = right.Number,
            },
            cancellationToken);
        order.ProviderCheckoutId = checkout.CheckoutId;
        order.CheckoutUrl = checkout.CheckoutUrl.ToString();
        await session.SaveAsync(order, cancellationToken);
        right.OrderId = order.Id;
        right.CheckoutUrl = order.CheckoutUrl;
        await AuditAsync(session, "entry-right.requested", AuditOutcomes.Succeeded, right, $"{type.Fee} {quote.Currency}", cancellationToken);
        await ReportAsync(right, quote, null, cancellationToken);
    }

    /// <summary>Called by the payment webhook for an order that buys an entry right, inside its transaction.</summary>
    public async Task PaidAsync(PaymentOrder order, CancellationToken cancellationToken)
    {
        var right = await unitOfWork.Session.GetAsync<EntryRight>(order.EntryRightId!.Value, LockMode.Upgrade, cancellationToken);
        if (right is null || right.Status != EntryRightStatuses.PaymentRequired)
        {
            return;
        }

        await StartApplyingAsync(right, timeProvider.GetUtcNow(), cancellationToken);
    }

    /// <summary>The payment failed or was cancelled: the right waits for payment again, with the same checkout.</summary>
    public async Task PaymentFailedAsync(PaymentOrder order, CancellationToken cancellationToken)
    {
        var right = await unitOfWork.Session.GetAsync<EntryRight>(order.EntryRightId!.Value, cancellationToken);
        if (right is { Status: var status } && status == EntryRightStatuses.PaymentRequired)
        {
            await ReportAsync(right, JsonSerializer.Deserialize<FeeQuote>(order.QuoteJson, Outbox.JsonOptions), "The payment did not go through. Try again.", cancellationToken);
        }
    }

    private async Task StartApplyingAsync(EntryRight right, DateTimeOffset now, CancellationToken cancellationToken)
    {
        right.Status = EntryRightStatuses.Applying;
        right.NextAttemptAt = now;
        right.UpdatedAt = now;
        await unitOfWork.Session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.EntryRightApply, MessagePurposes.PreTravelCheck, right.HomeDraftId.ToString(), new EntryRightApplyV1(right.Id), now, cancellationToken);
        await AuditAsync(unitOfWork.Session, "entry-right.paid", AuditOutcomes.Succeeded, right, null, cancellationToken);
        await ReportAsync(right, null, null, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> DueAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var applying = await unitOfWork.Session.Query<EntryRight>()
            .Where(r => r.Status == EntryRightStatuses.Applying && r.NextAttemptAt != null && r.NextAttemptAt <= now)
            .OrderBy(r => r.NextAttemptAt).Select(r => r.Id).Take(Batch).ToListAsync(cancellationToken);
        var expired = await unitOfWork.Session.Query<EntryRight>()
            .Where(r => r.Status == EntryRightStatuses.Issued && r.ValidUntil != null && r.ValidUntil <= now)
            .Select(r => r.Id).Take(Batch).ToListAsync(cancellationToken);
        return [.. applying, .. expired];
    }

    /// <summary>Asks the country's own eVisa system to issue the visa, or closes a right whose validity ran out.</summary>
    public async Task ProcessAsync(Guid entryRightId, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var right = await session.GetAsync<EntryRight>(entryRightId, LockMode.Upgrade, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (right is { Status: EntryRightStatuses.Issued } && right.ValidUntil <= now)
        {
            right.Status = EntryRightStatuses.Expired;
            right.UpdatedAt = now;
            await AuditAsync(session, "entry-right.expired", AuditOutcomes.Succeeded, right, null, cancellationToken);
            await ReportAsync(right, null, null, cancellationToken);
            return;
        }

        if (right is null || right.Status != EntryRightStatuses.Applying || right.NextAttemptAt is null || right.NextAttemptAt > now)
        {
            return;
        }

        var application = await session.GetAsync<DestinationApplication>(right.ApplicationId, cancellationToken);
        var authorisation = await session.Query<Authorisation>().Where(a => a.ApplicationId == right.ApplicationId && a.Status == AuthorisationStatus.Active).OrderByDescending(a => a.IssuedAt).FirstOrDefaultAsync(cancellationToken);
        var documentNumber = authorisation?.DocumentNumberProtected is { } protectedNumber ? caseStatus.Protector.Unprotect(protectedNumber) : null;
        if (authorisation is null || documentNumber is null)
        {
            right.Status = EntryRightStatuses.Refused;
            right.LastError = "the pre-clearance is no longer active";
            right.NextAttemptAt = null;
            right.UpdatedAt = now;
            await AuditAsync(session, "entry-right.refused", AuditOutcomes.Failed, right, right.LastError, cancellationToken);
            await ReportAsync(right, null, right.LastError, cancellationToken);
            return;
        }

        var definition = await CurrentDefinitionAsync(application, cancellationToken);
        var type = definition?.EntryTypes?.FirstOrDefault(t => t.Code == right.TypeCode);
        var validUntil = type?.ValidUntil(now, authorisation.ValidUntil) ?? authorisation.ValidUntil;
        var record = new NationalAuthorisationRecord(right.Number, 1, "issued", $"{authorisation.ProductCode}/{right.TypeCode}", now, validUntil,
            authorisation.DocumentType, authorisation.DocumentIssuingCountry, documentNumber, application.Nationality);
        try
        {
            right.EvisaReference = await national.RegisterAsync(record, cancellationToken);
            right.Status = EntryRightStatuses.Issued;
            right.IssuedAt = now;
            right.ValidUntil = validUntil;
            right.NextAttemptAt = null;
            right.LastError = null;
            right.UpdatedAt = now;
            await AuditAsync(session, "entry-right.issued", AuditOutcomes.Succeeded, right, right.EvisaReference, cancellationToken);
            await ReportAsync(right, null, null, cancellationToken);
        }
        catch (ProviderUnavailableException)
        {
            right.Attempts++;
            right.LastError = "eVisa system unavailable";
            var backoff = TimeSpan.FromMinutes(Math.Pow(2, Math.Min(right.Attempts - 1, 10)));
            right.NextAttemptAt = now + (backoff < SvcBorderWriteBack.MaxBackoff ? backoff : SvcBorderWriteBack.MaxBackoff);
            right.UpdatedAt = now;
            await AuditAsync(session, "entry-right.evisa-failed", AuditOutcomes.Failed, right, $"attempt {right.Attempts}", cancellationToken);
        }
    }

    /// <summary>A border entry under this application uses one entry of its issued right, if it has one.</summary>
    public async Task CountEntryAsync(Guid applicationId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var right = await session.Query<EntryRight>()
            .Where(r => r.ApplicationId == applicationId && r.Status == EntryRightStatuses.Issued && (r.ValidUntil == null || r.ValidUntil > at))
            .OrderBy(r => r.IssuedAt).FirstOrDefaultAsync(cancellationToken);
        if (right is null)
        {
            return;
        }

        right.EntriesUsed++;
        right.UpdatedAt = timeProvider.GetUtcNow();
        if (right.EntriesAllowed is { } allowed && right.EntriesUsed >= allowed)
        {
            right.Status = EntryRightStatuses.UsedUp;
            await AuditAsync(session, "entry-right.used-up", AuditOutcomes.Succeeded, right, $"{right.EntriesUsed} of {allowed}", cancellationToken);
        }

        await ReportAsync(right, null, null, cancellationToken);
    }

    /// <summary>The application's entry rights, newest first, for the case page and the trip workflow's facts.</summary>
    public async Task<IReadOnlyList<EntryRightView>> ForApplicationAsync(Guid applicationId, CancellationToken cancellationToken) =>
        (await unitOfWork.Session.Query<EntryRight>().Where(r => r.ApplicationId == applicationId).OrderByDescending(r => r.CreatedAt).ToListAsync(cancellationToken))
            .Select(View).ToList();

    public static EntryRightView View(EntryRight r) => new(r.Id, r.Number, r.TypeCode, r.Status, r.Amount, r.Currency, r.EvisaReference, r.EntriesAllowed, r.EntriesUsed, r.StayDays, r.IssuedAt, r.ValidUntil, r.LastError, r.CreatedAt);

    private async Task<ProductDefinition?> CurrentDefinitionAsync(DestinationApplication application, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var pinned = await session.GetAsync<ProductVersion>(application.ProductVersionId, cancellationToken);
        var current = await session.Query<ProductVersion>()
            .Where(p => p.ProductCode == pinned.ProductCode && p.Status == ProductVersionStatus.Published)
            .OrderByDescending(p => p.VersionNumber).FirstOrDefaultAsync(cancellationToken);
        return current is null ? null : ProductDefinition.Parse(current.DefinitionJson);
    }

    private async Task ReportAsync(EntryRight right, FeeQuote? quote, string? reason, CancellationToken cancellationToken) =>
        await unitOfWork.Session.EnqueueAsync(right.HomeDeployment, MessageTypes.EntryRightStatus, MessagePurposes.PreTravelCheck, right.HomeDraftId.ToString(),
            new EntryRightStatusV1(right.HomeDraftId, right.Id, right.TypeCode, right.Status, right.Number, quote, right.Status == EntryRightStatuses.PaymentRequired ? right.CheckoutUrl : null,
                right.EvisaReference, right.EntriesAllowed, right.EntriesUsed, right.StayDays, right.ValidUntil, reason, timeProvider.GetUtcNow()),
            timeProvider.GetUtcNow(), cancellationToken);

    private Task AuditAsync(ISession session, string action, string outcome, EntryRight right, string? reason, CancellationToken cancellationToken) =>
        audit.AppendAsync(session, new AuditEntry(Actor, action, outcome, TargetType: nameof(EntryRight), TargetId: right.Id.ToString(), Reason: reason, Purpose: MessagePurposes.PreTravelCheck, CorrelationId: right.HomeDraftId.ToString()), cancellationToken);
}
