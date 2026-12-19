using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Infra.NHibernate;

namespace Vnti.Infra.Services.Identity;

/// <summary>A staff member as shown in lists and records (OP item 8): display name, email on hover, never the account id.</summary>
public sealed record StaffRef(string Id, string Name, string? Email);

/// <summary>
/// OP item 8 (BRD-002 BR-GOV-05): resolves the account ids stored as actors (claims, decisions, audit, approvals) to the
/// staff member's display name and email. An actor that is not a staff account of this deployment (a system job, a
/// traveller's subject id, an integration client) is returned as it is, so nothing is lost.
/// </summary>
public sealed class SvcStaffDirectory(UnitOfWork unitOfWork)
{
    public async Task<IReadOnlyDictionary<string, StaffRef>> NamesAsync(IEnumerable<string?> actors, CancellationToken cancellationToken)
    {
        var distinct = actors.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a!).Distinct(StringComparer.Ordinal).ToList();
        var ids = distinct.Select(a => Guid.TryParse(a, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty).Distinct().ToList();
        var accounts = ids.Count == 0
            ? []
            : await unitOfWork.Session.Query<UserAccount>().Where(a => ids.Contains(a.Id) && a.Kind != AccountKind.Traveller)
                .Select(a => new { a.Id, a.DisplayName, a.Email }).ToListAsync(cancellationToken);
        var byId = accounts.ToDictionary(a => a.Id);
        return distinct.ToDictionary(a => a, a => Guid.TryParse(a, out var id) && byId.TryGetValue(id, out var account)
            ? new StaffRef(a, string.IsNullOrWhiteSpace(account.DisplayName) ? account.Email : account.DisplayName, account.Email)
            : new StaffRef(a, a, null), StringComparer.Ordinal);
    }

    public async Task<StaffRef?> OneAsync(string? actor, CancellationToken cancellationToken) =>
        actor is null ? null : (await NamesAsync([actor], cancellationToken))[actor];
}
