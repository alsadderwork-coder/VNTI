using System.Security.Cryptography;
using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Integration;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Audit;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Financial;
using Vnti.Infra.Services.Identity;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Travellers;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;


namespace Vnti.Infra.Services.Cards;

/// <summary>Home-country card settings (ADR-035): whether this country prints physical cards, and the card's validity.</summary>
public sealed class CardOptions
{
    public const string Section = "Programme:PhysicalCard";

    public bool Enabled { get; set; }

    /// <summary>Years a card is valid; never past the travel document (ABTC: five years).</summary>
    public int ValidityYears { get; set; } = 5;
}

public sealed record CardPrintOrderView(Guid Id, int CardVersion, string Reason, CardPrintStatus Status, string? Detail, DateTimeOffset RequestedAt, DateTimeOffset UpdatedAt);

public sealed record CardView(string CardNumber, int CardVersion, string HomeCountry, TravellerCardStatus Status, DateTimeOffset IssuedAt, DateTimeOffset ValidUntil, bool PhysicalCards, bool CanReprint, IReadOnlyList<CardPrintOrderView> PrintOrders);

/// <summary>
/// The traveller's pre-clearance card (ADR-035), issued by the home service like the ABTC home economy. A
/// destination's workflow step asks for it after a grant; the wallet card always lists every valid authorisation,
/// and where the home country prints cards the first request prints one. Later grants show on the wallet card at
/// once; a reprint (on request) makes the next card version. The card grants nothing: each destination decides on
/// its own signed authorisation.
/// </summary>
public sealed class SvcCards(
    UnitOfWork vault,
    SvcAudit vaultAudit,
    SvcProfile profiles,
    HomeSettings home,
    CardOptions options,
    ICardPrintProvider printer,
    SvcCatalogue catalogue,
    TimeProvider timeProvider)
{
    public const string Actor = "home-cards";
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // Crockford base32: no I, L, O, U
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly CardPrintStatus[] OpenStatuses = [CardPrintStatus.Requested, CardPrintStatus.Submitted, CardPrintStatus.Printed, CardPrintStatus.Dispatched];

    /// <summary>A destination's workflow reached its card issuance step for a granted application.</summary>
    public async Task IssueAsync(string sender, CardIssuanceRequestedV1 request, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var draft = await session.GetAsync<DestinationDraft>(request.DraftId, cancellationToken);
        if (draft is null || Deployments.Node(draft.Destination) != sender || !string.Equals(draft.Destination, request.Destination, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"{sender} may not ask for a card for draft {request.DraftId}.");
        }

        // ADR-049 decision 8: in a submission to several countries, nothing is issued or printed until every country has decided.
        var submission = await session.GetAsync<Submission>(draft.SubmissionId, cancellationToken);
        if (submission is not null && submission.CardReleasedAt is null)
        {
            draft.CardRequested = true;
            await AuditAsync(sender, "card.held", draft.TravellerId, $"{request.Destination} {request.AuthorisationNumber}: waiting until every country of the submission has decided", cancellationToken);
            return;
        }

        var print = submission is null || await PrintsAutomaticallyAsync(cancellationToken);
        await IssueForAsync(sender, draft.TravellerId, $"{request.Destination} {request.AuthorisationNumber}", print, new CardPrintDestination(draft.Destination, request.ValidUntil), cancellationToken);
    }

    /// <summary>
    /// ADR-049 decision 8: every country of the submission has decided. The card (wallet, and printed where this home
    /// country prints automatically) is issued when an approving country asked for it; only approved countries are on it.
    /// </summary>
    public async Task ReleaseAsync(Submission submission, IReadOnlyList<DestinationDraft> drafts, bool print, CancellationToken cancellationToken)
    {
        submission.CardReleasedAt = timeProvider.GetUtcNow();
        var asked = drafts.Where(d => d.CardRequested && d.Status == DraftStatus.Granted).OrderBy(d => d.Destination, StringComparer.Ordinal).ToList();
        if (asked.Count == 0)
        {
            await AuditAsync(Actor, "card.released", submission.TravellerId, $"submission {submission.Id}: no approving country has asked for a card yet", cancellationToken);
            return;
        }

        await IssueForAsync(Actor, submission.TravellerId, $"submission {submission.Id}: {string.Join(", ", asked.Select(d => d.Destination))}", print, null, cancellationToken);
    }

    private async Task<bool> PrintsAutomaticallyAsync(CancellationToken cancellationToken) =>
        (await catalogue.ProfileAsync(home.Country, cancellationToken))?.CardIssue != CardIssueModes.OnRequest;

    private async Task IssueForAsync(string actor, Guid travellerId, string reason, bool print, CardPrintDestination? requesting, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var traveller = await session.GetAsync<Traveller>(travellerId, global::NHibernate.LockMode.Upgrade, cancellationToken);
        var document = await profiles.ActiveTravelDocumentAsync(traveller.Id, cancellationToken);
        if (document is null)
        {
            await AuditAsync(actor, "card.not-issued", traveller.Id, $"no active travel document; {reason}", cancellationToken);
            return;
        }

        var now = timeProvider.GetUtcNow();
        var card = await ActiveCardAsync(traveller.Id, cancellationToken);
        if (card is not null && card.DocumentId == document.Id && card.ValidUntil > now)
        {
            // The wallet card shows the new grant at once; a printed card is not reprinted automatically.
            await AuditAsync(actor, "card.destination-added", traveller.Id, $"{reason} on card {card.CardNumber}", cancellationToken);
            return;
        }

        if (card is not null)
        {
            card.Status = TravellerCardStatus.Cancelled;
            await AuditAsync(Actor, "card.cancelled", traveller.Id, $"card {card.CardNumber}: travel document changed or card expired", cancellationToken);
        }

        var validUntil = new[] { now.AddYears(Math.Clamp(options.ValidityYears, 1, 10)), new DateTimeOffset(document.ExpiresOn.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero) }.Min();
        card = TravellerCard.Create(Guid.CreateVersion7(), traveller.Id, document.Id, home.Country, NewCardNumber(), now, validUntil);
        await session.SaveAsync(card, cancellationToken);
        await AuditAsync(actor, "card.issued", traveller.Id, $"card {card.CardNumber} after {reason}", cancellationToken);
        if (options.Enabled && print)
        {
            // The grant notice and this request travel separately; the requesting destination is on the card either way.
            await PrintAsync(traveller, document, card, "first-issue", cancellationToken, requesting);
        }
    }

    /// <summary>The traveller asks for a new physical card that shows their current authorisations.</summary>
    public async Task<CardView> ReprintAsync(Guid accountId, CancellationToken cancellationToken)
    {
        if (!options.Enabled)
        {
            throw ServiceProblemException.Conflict("no-physical-cards", "this home country does not print cards");
        }

        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var card = await ActiveCardAsync(traveller.Id, cancellationToken) ?? throw ServiceProblemException.Conflict("no-card", "you have no card yet; it is issued after your first grant");
        var orders = await OrdersAsync(card.Id, cancellationToken);
        if (orders.Any(IsOpen))
        {
            throw ServiceProblemException.Conflict("print-in-progress", "a card is already being printed");
        }

        var document = await profiles.ActiveTravelDocumentAsync(traveller.Id, cancellationToken)
            ?? throw ServiceProblemException.Conflict("no-document", "add your travel document first");
        if (orders.Count > 0)
        {
            card.CardVersion++;
        }

        await PrintAsync(traveller, document, card, orders.Count == 0 ? "first-issue" : "reprint", cancellationToken);
        await AuditAsync($"traveller:{accountId}", "card.reprint-requested", traveller.Id, $"card {card.CardNumber} version {card.CardVersion}", cancellationToken);
        return await ViewAsync(traveller.Id, cancellationToken) ?? throw new InvalidOperationException("card vanished");
    }

    public async Task<CardView?> ViewAsync(Guid travellerId, CancellationToken cancellationToken)
    {
        var card = await ActiveCardAsync(travellerId, cancellationToken);
        if (card is null)
        {
            return null;
        }

        var orders = await OrdersAsync(card.Id, cancellationToken);
        return new CardView(card.CardNumber, card.CardVersion, card.HomeCountry, card.Status, card.IssuedAt, card.ValidUntil, options.Enabled, options.Enabled && !orders.Any(IsOpen),
            orders.Select(o => new CardPrintOrderView(o.Id, o.CardVersion, o.Reason, o.Status, o.Detail, o.RequestedAt, o.UpdatedAt)).ToList());
    }

    /// <summary>
    /// Submits orders that could not be sent and reads the state of open ones. Returns the orders that changed. The home job
    /// and the traveller's card page both call this, so orders are claimed with FOR UPDATE SKIP LOCKED: one that the other
    /// is refreshing right now is left to it. Without the claim the later of the two failed as a concurrent change: the
    /// page with a 409, or the whole job pass with the reminders it had sent.
    /// </summary>
    public async Task<int> RefreshOrdersAsync(Guid? travellerId, CancellationToken cancellationToken)
    {
        var ofTraveller = travellerId is null ? string.Empty : "AND o.traveller_id = :traveller ";
        var query = vault.Session.CreateSQLQuery($"SELECT {{o.*}} FROM card_print_order o WHERE o.status IN (:open) {ofTraveller}ORDER BY o.requested_at LIMIT 100 FOR UPDATE SKIP LOCKED")
            .AddEntity("o", typeof(CardPrintOrder))
            .SetParameterList("open", OpenStatuses.Select(s => s.ToString()).ToArray());
        if (travellerId is { } id)
        {
            query.SetParameter("traveller", id);
        }

        var changed = 0;
        foreach (var order in await query.ListAsync<CardPrintOrder>(cancellationToken))
        {
            if (await RefreshAsync(order, cancellationToken))
            {
                changed++;
            }
        }

        return changed;
    }

    private async Task PrintAsync(Traveller traveller, TravelDocument document, TravellerCard card, string reason, CancellationToken cancellationToken, CardPrintDestination? requesting = null)
    {
        var personal = profiles.ReadPersonal(traveller) ?? throw ServiceProblemException.Conflict("profile-incomplete", "complete your profile first");
        var now = timeProvider.GetUtcNow();
        var held = await HeldSubmissionsAsync(vault.Session, traveller.Id, cancellationToken);
        var destinations = (await vault.Session.Query<DestinationDraft>()
            .Where(d => d.TravellerId == traveller.Id && d.Status == DraftStatus.Granted && d.ValidUntil > now)
            .OrderBy(d => d.Destination)
            .Select(d => new { d.Destination, d.ValidUntil, d.SubmissionId })
            .ToListAsync(cancellationToken))
            .Where(d => !held.Contains(d.SubmissionId))
            .ToList();
        var content = new CardPrintRequest(card.CardNumber, card.CardVersion, card.HomeCountry, personal.GivenNames, personal.Surname, personal.DateOfBirth, personal.Nationality,
            profiles.DecryptNumber(document), document.ExpiresOn, card.ValidUntil,
            destinations.Select(d => new CardPrintDestination(d.Destination, d.ValidUntil!.Value))
                .Concat(requesting is not null && destinations.All(d => d.Destination != requesting.Country) ? [requesting] : [])
                .OrderBy(d => d.Country, StringComparer.Ordinal)
                .ToList());
        var order = CardPrintOrder.Create(Guid.CreateVersion7(), card.Id, traveller.Id, card.CardVersion, reason, JsonSerializer.Serialize(content, Json), now);
        await vault.Session.SaveAsync(order, cancellationToken);
        await RefreshAsync(order, cancellationToken);
    }

    private async Task<bool> RefreshAsync(CardPrintOrder order, CancellationToken cancellationToken)
    {
        var before = order.Status;
        try
        {
            if (order.ProviderReference is null)
            {
                var request = JsonSerializer.Deserialize<CardPrintRequest>(order.ContentJson, Json)!;
                order.ProviderReference = await printer.SubmitAsync(request, cancellationToken);
                order.Status = CardPrintStatus.Submitted;
                order.Detail = null;
            }
            else
            {
                var state = await printer.StatusAsync(order.ProviderReference, cancellationToken);
                if (Enum.TryParse<CardPrintStatus>(state.Status, ignoreCase: true, out var status) && status != CardPrintStatus.Requested)
                {
                    order.Status = status;
                    order.Detail = state.Detail;
                }
            }
        }
        catch (ProviderUnavailableException)
        {
            order.Detail = "print bureau unavailable; retried by the home job";
        }

        order.UpdatedAt = timeProvider.GetUtcNow();
        if (order.Status == before)
        {
            return false;
        }

        await AuditAsync(Actor, "card.print-" + order.Status.ToString().ToLowerInvariant(), order.TravellerId, $"order {order.Id} version {order.CardVersion}", cancellationToken);
        return true;
    }

    /// <summary>ADR-049: submissions whose countries have not all decided; their grants are not on any card yet.</summary>
    public static async Task<HashSet<Guid>> HeldSubmissionsAsync(global::NHibernate.ISession session, Guid travellerId, CancellationToken cancellationToken) =>
        (await session.Query<Submission>().Where(s => s.TravellerId == travellerId && s.CardReleasedAt == null).Select(s => s.Id).ToListAsync(cancellationToken)).ToHashSet();

    private Task<TravellerCard?> ActiveCardAsync(Guid travellerId, CancellationToken cancellationToken) =>
        vault.Session.Query<TravellerCard>().Where(c => c.TravellerId == travellerId && c.Status == TravellerCardStatus.Active).SingleOrDefaultAsync(cancellationToken)!;

    private async Task<List<CardPrintOrder>> OrdersAsync(Guid cardId, CancellationToken cancellationToken) =>
        await vault.Session.Query<CardPrintOrder>().Where(o => o.CardId == cardId).OrderByDescending(o => o.RequestedAt).ToListAsync(cancellationToken);

    private static bool IsOpen(CardPrintOrder order) => OpenStatuses.Contains(order.Status);

    private string NewCardNumber()
    {
        Span<char> code = stackalloc char[8];
        for (var i = 0; i < code.Length; i++)
        {
            code[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return $"VNTI-{home.Country}-{code}";
    }

    private Task AuditAsync(string actor, string action, Guid travellerId, string reason, CancellationToken cancellationToken) =>
        vaultAudit.AppendAsync(vault.Session, new AuditEntry(actor, action, AuditOutcomes.Succeeded, TargetType: nameof(Traveller), TargetId: travellerId.ToString(), Reason: reason), cancellationToken);
}
