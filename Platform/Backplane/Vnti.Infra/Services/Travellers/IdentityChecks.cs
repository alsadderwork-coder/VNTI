using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Applications;

namespace Vnti.Infra.Services.Travellers;

/// <summary>
/// ADR-086: every new application and every renewal is made on an identity check of its own. Changing an application that
/// was not paid yet, and adding a country to one, use the check it already has.
/// </summary>
internal static class IdentityChecks
{
    /// <summary>True when a new application or a renewal of this traveller needs a new check first.</summary>
    public static async Task<bool> DueAsync(ISession session, Traveller traveller, CancellationToken cancellationToken)
    {
        if (traveller.IdentityUsedAt is not { } used || traveller.IdentityCheckedAt > used)
        {
            return false;
        }

        // The draft the new application replaces: the same application, asked nothing twice.
        var last = await session.Query<Submission>().Where(s => s.TravellerId == traveller.Id && s.DiscardedAt == null).OrderByDescending(s => s.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        if (last is null)
        {
            return true;
        }

        var lines = await session.Query<DestinationDraft>().Where(d => d.SubmissionId == last.Id).ToListAsync(cancellationToken);
        return !SubmissionStatusRules.IsDraft([.. lines.Select(d => new SubmissionPart(d.Role, d.Status, d.Id == last.FirstApprovalDraftId, d.IdentityCheckUrl is not null))]);
    }
}
