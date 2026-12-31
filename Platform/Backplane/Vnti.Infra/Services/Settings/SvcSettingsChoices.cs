using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services;
using Vnti.Core.Services.Messaging;
using Vnti.Core.Services.Applications;
using Vnti.Core.Services.Catalogue;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Services.Workflow;

namespace Vnti.Infra.Services.Settings;

public sealed record WorkflowChoice(string Code, string Name, int Version, bool ForTrips);

public sealed record ConnectionChoice(string Name, string? Description);

/// <param name="Workflows">The published workflows, with whether a trip can run each.</param>
/// <param name="Connections">The connections approved for personal data, which the question about fines needs.</param>
/// <param name="Documents">The document types of the country's own list, for the ones it never sends.</param>
public sealed record SettingsChoices(IReadOnlyList<WorkflowChoice> Workflows, IReadOnlyList<ConnectionChoice> Connections, IReadOnlyList<LookupOption> Documents);

/// <summary>ADR-093: what the settings page of a country offers for its workflows and its national system, and the check that a chosen one works.</summary>
public sealed class SvcSettingsChoices(UnitOfWork unitOfWork, SvcWorkflowHttp http, SvcCountryLookups lookups)
{
    public async Task<SettingsChoices> GetAsync(CancellationToken cancellationToken)
    {
        var blocks = await unitOfWork.Session.Query<WorkflowBlock>().Where(b => b.Status == WorkflowBlockStatus.Published).ToListAsync(cancellationToken);
        return new SettingsChoices(
            [.. blocks.GroupBy(b => b.Code).Select(g => g.MaxBy(b => b.VersionNumber)!).OrderBy(b => b.Name, StringComparer.Ordinal)
                .Select(b => new WorkflowChoice(b.Code, b.Name, b.VersionNumber, TripWorkflows.Problems(SvcWorkflowBlocks.Steps(b)).Count == 0))],
            [.. (await http.ConnectionsAsync(cancellationToken)).Where(c => c is { PersonalData: true, Problem: null }).Select(c => new ConnectionChoice(c.Name, c.Description))],
            (await lookups.ActiveAsync(cancellationToken)).GetValueOrDefault(InformationDocuments.LookupCode) ?? []);
    }

    /// <summary>Checked when a version is submitted: a setting that names something that is not there would only fail with the first trip.</summary>
    public async Task RequireUsableAsync(CountrySettingsBody body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (body.Trips is not { } trips)
        {
            return;
        }

        var choices = await GetAsync(cancellationToken);
        if (trips.Workflow is { Length: > 0 } workflow && !choices.Workflows.Any(w => w.Code == workflow && w.ForTrips))
        {
            throw ServiceProblemException.Invalid("trip-workflow", $"'{workflow}' is not a published workflow that a trip can run: it may not take payment, issue a card or start an identity session");
        }

        if (trips.AskFines && !choices.Connections.Any(c => c.Name == trips.FinesConnection))
        {
            throw ServiceProblemException.Invalid("fines-connection", $"the connection '{trips.FinesConnection}' does not exist, or is not approved for personal data (Workflow > Connections)");
        }
    }
}
