using System.Text.Json;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Travellers;

namespace Vnti.Infra.Services.Trips;

/// <summary>An entry type the destination offers the traveller's nationality, as Get clearance shows it.</summary>
public sealed record EntryTypeOffer(string Code, LocalText Label, LocalText? Description, decimal Fee, string Currency, int? Entries, int StayDays, int? ValidDays);

/// <summary>The traveller's copy of an entry right, as the destination last reported it.</summary>
public sealed record TravellerEntryRightView(Guid Id, Guid DraftId, string Destination, string TypeCode, string Status, string? Number, FeeQuote? Quote, string? CheckoutUrl,
    string? EvisaReference, int? EntriesAllowed, int EntriesUsed, int StayDays, DateTimeOffset? ValidUntil, string? Reason, DateTimeOffset CreatedAt);

/// <summary>
/// ADR-074, home side: at trip time the traveller's nationality may need an entry right (the destination's own visa,
/// issued by its eVisa system). This service offers the destination's entry types, asks the destination for one, keeps
/// the destination's status reports, and tells Get clearance whether a usable right is held. The fee is paid to the
/// destination's merchant; this service never takes it.
/// </summary>
public sealed class SvcTravellerEntryRights(UnitOfWork vault, SvcAudit vaultAudit, SvcProfile profiles, SvcCatalogue catalogue, TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The entry types the destination of a granted draft offers this nationality; empty when none is needed.</summary>
    public async Task<IReadOnlyList<EntryTypeOffer>> OffersAsync(DestinationDraft draft, string? nationality, CancellationToken cancellationToken)
    {
        var publication = (await catalogue.FindCurrentAsync(draft.Destination, draft.ProductCode, cancellationToken))?.Publication
            ?? await catalogue.PublicationAsync(draft.Destination, draft.ProductCode, draft.ProductVersion, cancellationToken);
        if (publication is null)
        {
            return [];
        }

        return EntryTypeDefinition.For(publication.EntryTypes, nationality)
            .Select(t => new EntryTypeOffer(t.Code, t.Label, t.Description, t.Fee, publication.Currency, t.Entries, t.StayDays, t.ValidDays))
            .ToList();
    }

    public async Task<IReadOnlyList<TravellerEntryRightView>> ListAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var rights = await vault.Session.Query<TravellerEntryRight>().Where(r => r.TravellerId == traveller.Id).OrderByDescending(r => r.CreatedAt).Take(100).ToListAsync(cancellationToken);
        return rights.Select(View).ToList();
    }

    public async Task<IReadOnlyList<TravellerEntryRightView>> ForDraftAsync(Guid draftId, CancellationToken cancellationToken)
    {
        var rights = await vault.Session.Query<TravellerEntryRight>().Where(r => r.DraftId == draftId).OrderByDescending(r => r.CreatedAt).Take(20).ToListAsync(cancellationToken);
        return rights.Select(View).ToList();
    }

    /// <summary>
    /// True when the trip may go ahead as far as entry rights go: the destination offers this nationality no entry
    /// type, or the traveller holds an issued right that is still valid and has entries left.
    /// </summary>
    public async Task<bool> SatisfiedAsync(DestinationDraft draft, string? nationality, CancellationToken cancellationToken)
    {
        if ((await OffersAsync(draft, nationality, cancellationToken)).Count == 0)
        {
            return true;
        }

        var now = timeProvider.GetUtcNow();
        var rights = await vault.Session.Query<TravellerEntryRight>().Where(r => r.DraftId == draft.Id && r.Status == EntryRightStatuses.Issued).ToListAsync(cancellationToken);
        return rights.Any(r => (r.ValidUntil is null || r.ValidUntil > now) && (r.EntriesAllowed is null || r.EntriesUsed < r.EntriesAllowed));
    }

    public async Task<IReadOnlyList<TravellerEntryRightView>> ByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var rights = ids.Count == 0 ? [] : await vault.Session.Query<TravellerEntryRight>().Where(r => ids.Contains(r.Id)).ToListAsync(cancellationToken);
        return rights.Select(View).ToList();
    }

    public async Task RequireOfferedAsync(DestinationDraft draft, string? nationality, string typeCode, CancellationToken cancellationToken)
    {
        if ((await OffersAsync(draft, nationality, cancellationToken)).All(o => o.Code != typeCode.Trim()))
        {
            throw ServiceProblemException.Invalid("entryType", $"{draft.Destination} does not offer entry type '{typeCode}' to your nationality");
        }
    }

    /// <summary>
    /// ADR-087: the entry right for a trip whose identity check passed (<see cref="SvcTrips.DeclareAsync"/> is the only
    /// caller, so no right is asked for without a check). A request of the same type that is still under way, for instance
    /// of a trip removed before it was paid, is taken over instead of asked and paid twice.
    /// </summary>
    public async Task<TravellerEntryRight> RequestForTripAsync(Traveller traveller, DestinationDraft draft, string typeCode, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var code = typeCode.Trim();
        var underWay = await session.Query<TravellerEntryRight>()
            .Where(r => r.DraftId == draft.Id && r.TypeCode == code && EntryRightStatuses.UnderWay.Contains(r.Status))
            .OrderByDescending(r => r.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (underWay is not null)
        {
            return underWay;
        }

        var now = timeProvider.GetUtcNow();
        var right = TravellerEntryRight.Create(Guid.CreateVersion7(), traveller.Id, draft.Id, draft.Destination, code, EntryRightStatuses.Requested, now);
        await session.SaveAsync(right, cancellationToken);
        await session.EnqueueAsync(Deployments.Node(draft.Destination), MessageTypes.EntryRightRequested, MessagePurposes.PreTravelCheck, draft.Id.ToString(),
            new EntryRightRequestedV1(draft.Id, right.Id, code), now, cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(traveller.AccountId.ToString(), "entry-right.requested", AuditOutcomes.Succeeded, TargetType: nameof(TravellerEntryRight), TargetId: right.Id.ToString(),
            Reason: code, Purpose: MessagePurposes.PreTravelCheck, CorrelationId: draft.Id.ToString()), cancellationToken);
        return right;
    }

    /// <summary>The destination's report. Only the destination of the draft may send it; the traveller is told when it changes.</summary>
    public async Task ApplyStatusAsync(string sender, EntryRightStatusV1 status, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var right = await session.GetAsync<TravellerEntryRight>(status.EntryRightId, LockMode.Upgrade, cancellationToken);
        if (right is null || right.DraftId != status.DraftId || Deployments.Node(right.Destination) != sender)
        {
            throw new InvalidOperationException($"{sender} may not report entry right {status.EntryRightId}.");
        }

        var changed = right.Status != status.Status;
        right.Status = status.Status;
        right.Number = status.Number;
        right.QuoteJson = status.Quote is null ? right.QuoteJson : JsonSerializer.Serialize(status.Quote, Json);
        right.CheckoutUrl = status.CheckoutUrl;
        right.EvisaReference = status.EvisaReference;
        right.EntriesAllowed = status.EntriesAllowed;
        right.EntriesUsed = status.EntriesUsed;
        right.StayDays = status.StayDays;
        right.ValidUntil = status.ValidUntil;
        right.Reason = status.Reason;
        right.UpdatedAt = timeProvider.GetUtcNow();
        if (!changed)
        {
            return;
        }

        var traveller = await session.GetAsync<Traveller>((await session.GetAsync<DestinationDraft>(right.DraftId, cancellationToken)).TravellerId, cancellationToken);
        var (subject, body) = Notice(right, traveller.PreferredLanguage == "ar");
        if (subject is not null)
        {
            await session.EnqueueAsync(OutboxMessage.LocalRecipient, MessageTypes.NotifyTraveller, MessagePurposes.TravellerNotification, $"{right.Id}:{right.Status}",
                new NotifyTravellerV1(traveller.AccountId, subject, body!), right.UpdatedAt, cancellationToken);
        }

        await vaultAudit.AppendAsync(session, new AuditEntry(sender, "entry-right.status", AuditOutcomes.Succeeded, TargetType: nameof(TravellerEntryRight), TargetId: right.Id.ToString(),
            Reason: right.Status, Purpose: MessagePurposes.PreTravelCheck, CorrelationId: right.DraftId.ToString()), cancellationToken);
    }

    private static (string? Subject, string? Body) Notice(TravellerEntryRight right, bool arabic) => (right.Status, arabic) switch
    {
        (EntryRightStatuses.PaymentRequired, false) => ($"Pay for your entry to {right.Destination}", "Your trip waits for its entry right. Open My trips to pay."),
        (EntryRightStatuses.PaymentRequired, true) => ($"ادفع رسوم الدخول إلى {right.Destination}", "رحلتك تنتظر حق الدخول. افتح «رحلاتي» للدفع."),
        (EntryRightStatuses.Issued, false) => ($"Your entry to {right.Destination} is issued", $"{right.Destination} issued your entry right {right.Number}. A trip that waited for it goes for clearance by itself."),
        (EntryRightStatuses.Issued, true) => ($"صدر حق دخولك إلى {right.Destination}", $"أصدرت {right.Destination} حق الدخول {right.Number}. الرحلة التي كانت تنتظره تُرسل للتصريح تلقائياً."),
        (EntryRightStatuses.Refused, false) => ($"Your entry to {right.Destination} was not issued", "Open My trips to see why."),
        (EntryRightStatuses.Refused, true) => ($"لم يصدر حق دخولك إلى {right.Destination}", "افتح «رحلاتي» لمعرفة السبب."),
        (EntryRightStatuses.UsedUp, false) => ($"Your entry right for {right.Destination} is used up", "You choose a new one when you add your next trip."),
        (EntryRightStatuses.UsedUp, true) => ($"استُنفد حق دخولك إلى {right.Destination}", "تختار حقاً جديداً عند إضافة رحلتك القادمة."),
        _ => (null, null),
    };

    public static TravellerEntryRightView View(TravellerEntryRight r) => new(r.Id, r.DraftId, r.Destination, r.TypeCode, r.Status, r.Number,
        r.QuoteJson is null ? null : JsonSerializer.Deserialize<FeeQuote>(r.QuoteJson, Json), r.CheckoutUrl, r.EvisaReference, r.EntriesAllowed, r.EntriesUsed, r.StayDays, r.ValidUntil, r.Reason, r.CreatedAt);
}
