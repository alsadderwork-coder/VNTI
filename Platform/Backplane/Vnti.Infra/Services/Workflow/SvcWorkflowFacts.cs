using System.Text.Json;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.NHibernate.Mapping;
using Vnti.Infra.NHibernate.Types;
using Vnti.Infra.Services.Applications;
using Vnti.Infra.Services.Assessments;
using Vnti.Infra.Services.Authorisations;
using Vnti.Infra.Services.Catalogue;
using Vnti.Infra.Services.Exchange;
using Vnti.Infra.Services.Integrations;
using Vnti.Infra.Services.Movement;
using Vnti.Infra.Services.Notifications;
using Vnti.Infra.Services.Payments;
using Vnti.Infra.Services.Reporting;
using Vnti.Infra.Services.Scheduling;
using Vnti.Infra.Services.Trips;
using Vnti.Infra.Services.Wallet;
using Vnti.Infra.Settings;

namespace Vnti.Infra.Services.Workflow;

/// <summary>
/// Gathers the facts a condition reads (ADR-038 C5) from this node's own case: the package, the latest result of
/// each activity, the latest assessment round and what HTTP steps saved on the run. Read once per decision point.
/// </summary>
public sealed class SvcWorkflowFacts(UnitOfWork unitOfWork, NodeSettings node, Settings.CountrySettingsCache settings, SvcOwnHistory history)
{
    public async Task<Dictionary<string, string?>> ForAsync(DestinationApplication application, SubmissionPackageV1 package, WorkflowInstance? instance, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var checks = await session.Query<ExternalCheck>().Where(c => c.ApplicationId == application.Id)
            .Select(c => new { c.CheckKind, c.Status, c.ResultCode, c.CompletedAt }).ToListAsync(cancellationToken);
        var round = await session.Query<AssessmentFinding>().Where(f => f.ApplicationId == application.Id).Select(f => (int?)f.Round).MaxAsync(cancellationToken);
        var findings = round is null
            ? []
            : await session.Query<AssessmentFinding>().Where(f => f.ApplicationId == application.Id && f.Round == round).Select(f => new { f.Dimension, f.Outcome }).ToListAsync(cancellationToken);

        var facts = Static(application, package);
        // ADR-061 decision 6: partially verified as this country counts in-person confirmations.
        var preferences = (await settings.GetAsync(cancellationToken)).Body.Applications ?? new Settings.ApplicationPreferences();
        facts[WorkflowFacts.PartiallyVerified] = Bool(Vnti.Core.Services.Identity.PartialVerification.IsPartialFor(package.Applicant, package.Evidence, node.CountryValue, preferences.TrustOtherConfirmations));
        foreach (var latest in checks.GroupBy(c => c.CheckKind).Select(g => g.OrderByDescending(c => c.CompletedAt).First()))
        {
            facts[WorkflowFacts.ActivityPrefix + latest.CheckKind] = latest.Status == CheckStatus.Completed ? latest.ResultCode : "unavailable";
        }

        foreach (var dimension in findings.GroupBy(f => f.Dimension))
        {
            facts[WorkflowFacts.FindingPrefix + dimension.Key] = Worst(dimension.Select(f => f.Outcome)).ToString();
        }

        facts[WorkflowFacts.AllSatisfied] = round is null ? null : Bool(findings.All(f => f.Outcome == FindingOutcome.Satisfied));
        foreach (var (key, value) in SvcOwnHistory.Facts(await history.ForAsync(application, cancellationToken)))
        {
            facts[key] = value;
        }

        // OP item 27: on a trip path, age and passport validity are read at the arrival date.
        if (instance?.TripCheckId is { } tripCheckId && await session.GetAsync<TripCheck>(tripCheckId, cancellationToken) is { } trip)
        {
            foreach (var (key, value) in WorkflowFacts.DatedFacts(package.Applicant.DateOfBirth, package.Document.ExpiresOn, trip.ArrivalDate))
            {
                facts[key] = value;
            }
        }

        foreach (var (key, value) in Saved(instance))
        {
            facts[key] = value;
        }

        return facts;
    }

    /// <summary>Facts that come from the package alone.</summary>
    public static Dictionary<string, string?> Static(DestinationApplication application, SubmissionPackageV1 package)
    {
        var facts = WorkflowFacts.FromPackage(package, application.ApplicationNumber, application.ProductCode, application.ProductVersionNumber, application.Expedited, application.Priority, DateOnly.FromDateTime(application.ReceivedAt.UtcDateTime));

        // ADR-049 decision 5: this country's risk level, once assessed.
        if (application.RiskLevel is { } level)
        {
            facts[WorkflowFacts.RiskLevel] = level;
            facts[WorkflowFacts.RiskLikelihood] = application.RiskLikelihood?.ToString(System.Globalization.CultureInfo.InvariantCulture);
            facts[WorkflowFacts.RiskSeverity] = application.RiskSeverity?.ToString(System.Globalization.CultureInfo.InvariantCulture);
            facts[WorkflowFacts.RiskMatrix] = application.RiskMatrix is { } matrix ? matrix.Split(' ')[0] : null;
        }

        return facts;
    }

    public static IReadOnlyDictionary<string, string> Saved(WorkflowInstance? instance) =>
        string.IsNullOrEmpty(instance?.FactsJson)
            ? new Dictionary<string, string>()
            : JsonSerializer.Deserialize<Dictionary<string, string>>(instance.FactsJson) ?? [];

    public static void Save(WorkflowInstance instance, IReadOnlyDictionary<string, string> values)
    {
        var saved = new Dictionary<string, string>(Saved(instance), StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            saved[key] = value;
        }

        instance.FactsJson = JsonSerializer.Serialize(saved);
    }

    /// <summary>Drops the saved facts whose names start with <paramref name="prefix"/> (ADR-041: trip facts after the check).</summary>
    public static void Remove(WorkflowInstance instance, string prefix)
    {
        var kept = Saved(instance).Where(f => !f.Key.StartsWith(prefix, StringComparison.Ordinal)).ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal);
        instance.FactsJson = kept.Count == 0 ? null : JsonSerializer.Serialize(kept);
    }

    private static string Bool(bool value) => value ? "true" : "false";

    /// <summary>One outcome per dimension: the least favourable finding decides.</summary>
    private static FindingOutcome Worst(IEnumerable<FindingOutcome> outcomes) =>
        outcomes.OrderByDescending(o => o switch
        {
            FindingOutcome.NotSatisfied => 3,
            FindingOutcome.ReviewRequired => 2,
            FindingOutcome.Unknown => 1,
            _ => 0,
        }).First();
}
