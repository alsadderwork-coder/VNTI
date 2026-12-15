using System.Security.Cryptography;
using NHibernate;
using NHibernate.Linq;
using Vnti.Core.Domain.Travellers;

namespace Vnti.Infra.Services.Home;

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
