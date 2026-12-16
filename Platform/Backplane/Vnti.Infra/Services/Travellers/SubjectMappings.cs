using System.Security.Cryptography;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Infra.EventHandlers;
using Vnti.Infra.Integration;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Attachments;
using Vnti.Infra.Services.Cards;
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

/// <summary>Pairwise subject ids: each destination knows a traveller only by its own random id.</summary>
public static class SubjectMappings
{
    public static async Task<SubjectMapping> GetOrCreateAsync(ISession vaultSession, Guid travellerId, string destination, CancellationToken cancellationToken)
    {
        var mapping = await vaultSession.Query<SubjectMapping>().SingleOrDefaultAsync(m => m.TravellerId == travellerId && m.Destination == destination, cancellationToken);
        if (mapping is null)
        {
            mapping = SubjectMapping.Create(Guid.CreateVersion7(), travellerId, destination, $"sub-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))}");
            await vaultSession.SaveAsync(mapping, cancellationToken);
        }

        return mapping;
    }

    public static Task<SubjectMapping?> FindAsync(ISession vaultSession, string destination, string subjectId, CancellationToken cancellationToken) =>
        vaultSession.Query<SubjectMapping>().SingleOrDefaultAsync(m => m.Destination == destination && m.SubjectId == subjectId, cancellationToken)!;
}
