using NHibernate.Linq;
using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.EventHandlers;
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
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Trust;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Travellers;

/// <summary>One line of the traveller's disclosure log: who received which data, when and why.</summary>
public sealed record DisclosureLogEntry(DateTimeOffset At, string RecipientKind, string Recipient, string Destination, string Purpose, IReadOnlyList<string> Fields, string? LegalBasis, string? Note);

/// <summary>
/// The traveller's disclosure log (FR-AUD-011), assembled from three records: the consent sent with each
/// destination application, cross-border answers a country released to another, and verifier and carrier
/// checks reported by destination nodes. Entries a destination's law requires to be withheld are stored
/// with their legal basis and left out of the traveller's view.
/// </summary>
public sealed class SvcDisclosureLog(UnitOfWork vault, SvcAudit vaultAudit, SvcProfile profiles, TimeProvider timeProvider)
{
    public async Task RecordAsync(string sender, DisclosureNoticeV1 notice, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var country = Deployments.CountryOf(sender) ?? throw new InvalidOperationException($"Disclosure notice from non-node sender {sender}.");
        var mapping = await session.Query<SubjectMapping>().FirstOrDefaultAsync(m => m.Destination == country && m.SubjectId == notice.SubjectId, cancellationToken);
        if (mapping is null)
        {
            await vaultAudit.AppendAsync(session, new AuditEntry(sender, "disclosure.unmatched", AuditOutcomes.Denied, Reason: "no traveller for this subject at this destination"), cancellationToken);
            return;
        }

        var now = timeProvider.GetUtcNow();
        await session.SaveAsync(DisclosureRecord.Create(Guid.CreateVersion7(), mapping.TravellerId, country, notice.RecipientKind, notice.Recipient, notice.Purpose, notice.Fields, notice.OccurredAt, notice.WithheldLegalBasis, now), cancellationToken);
        await vaultAudit.AppendAsync(session, new AuditEntry(sender, "disclosure.recorded", AuditOutcomes.Succeeded, TargetType: nameof(Traveller), TargetId: mapping.TravellerId.ToString(), Purpose: notice.Purpose, Reason: notice.WithheldLegalBasis is null ? notice.Recipient : $"withheld: {notice.WithheldLegalBasis}"), cancellationToken);
    }

    public async Task<IReadOnlyList<DisclosureLogEntry>> ListAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var session = vault.Session;
        var traveller = await profiles.GetTravellerAsync(accountId, cancellationToken);
        var consents = await session.Query<ConsentRecord>().Where(c => c.TravellerId == traveller.Id).ToListAsync(cancellationToken);
        var routes = await session.Query<DataAccessRoute>().Where(r => r.TravellerId == traveller.Id && r.Outcome == DataAccessOutcomes.Released).ToListAsync(cancellationToken);
        var records = await session.Query<DisclosureRecord>().Where(r => r.TravellerId == traveller.Id && r.WithheldLegalBasis == null).ToListAsync(cancellationToken);

        static IReadOnlyList<string> Split(string value) => value.Split(',', StringSplitOptions.RemoveEmptyEntries);
        return consents.Select(c => new DisclosureLogEntry(c.GrantedAt, DisclosureRecipients.Destination, c.Destination, c.Destination, c.Purpose, Split(c.DisclosedFields), "your consent", c.WithdrawnAt is null ? null : $"consent withdrawn {c.WithdrawnAt:yyyy-MM-dd}"))
            .Concat(routes.Select(r => new DisclosureLogEntry(r.RespondedAt ?? r.ForwardedAt, DisclosureRecipients.Country, r.RequesterCountry, r.SourceCountry, r.Purpose, Split(r.Scope), r.LegalBasis, $"released by {r.SourceCountry}")))
            .Concat(records.Select(r => new DisclosureLogEntry(r.OccurredAt, r.RecipientKind, r.Recipient, r.Destination, r.Purpose, Split(r.Fields), null, null)))
            .OrderByDescending(e => e.At)
            .ToList();
    }
}
