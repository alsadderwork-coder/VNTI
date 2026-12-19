using System.Globalization;
using NHibernate.Linq;
using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Catalogue;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.NHibernate;
using Vnti.Infra.Security;

namespace Vnti.Infra.Services.Applications;

/// <summary>
/// One of this country's earlier decisions on the same person (ADR-063, walkthrough item 5). MatchedOn says how it was
/// found: "document" (same travel document number), "identity" (same name, date of birth and nationality) or "both".
/// </summary>
public sealed record PreviousDecisionView(string ApplicationNumber, string ProductCode, DecisionOutcome Outcome, DecisionStage Stage, DateTimeOffset DecidedAt, string MatchedOn, bool Revoked);

/// <summary>
/// ADR-063 (walkthrough item 5): matches an application against this country's OWN earlier applications and decisions,
/// by the keyed document number lookup or the keyed identity lookup of this node. No other country is asked and nothing
/// leaves this node; the result is shown to the officer and read by conditions and risk criteria as history.* facts.
/// </summary>
public sealed class SvcOwnHistory(UnitOfWork unitOfWork)
{
    public const int MaxShown = 20;

    /// <summary>Keyed HMAC of the normalised name, date of birth and nationality, as the home service forms its own (FR-ID-012).</summary>
    public static string IdentityLookupOf(FieldProtector protector, ApplicantData applicant) =>
        protector.Lookup(string.Join('|', Normalise(applicant.Surname), Normalise(applicant.GivenNames), applicant.DateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), applicant.Nationality.ToUpperInvariant()));

    /// <summary>OP item 2: keyed HMAC of a name as typed in a search or as received (case, spaces and separators ignored).</summary>
    public static string NameLookupOf(FieldProtector protector, string name) => protector.Lookup($"name|{Normalise(name)}");

    /// <summary>OP item 19: keyed HMAC of passport number, issuing country and date of birth, as a member's direct request names the person.</summary>
    public static string PersonLookupOf(FieldProtector protector, string documentNumber, string issuingCountry, DateOnly dateOfBirth) =>
        protector.Lookup(string.Join('|', documentNumber.Trim().ToUpperInvariant(), issuingCountry.Trim().ToUpperInvariant(), dateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

    private static string Normalise(string name) => string.Join(' ', name.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The latest decision of each earlier application of the person here, newest first.</summary>
    public async Task<IReadOnlyList<PreviousDecisionView>> ForAsync(DestinationApplication application, CancellationToken cancellationToken)
    {
        var session = unitOfWork.Session;
        var document = application.DocumentNumberLookup;
        var identity = application.IdentityLookup;
        var earlier = await session.Query<DestinationApplication>()
            .Where(a => a.Id != application.Id && (a.DocumentNumberLookup == document || (identity != null && a.IdentityLookup == identity)))
            .Select(a => new { a.Id, a.ApplicationNumber, a.ProductCode, a.DocumentNumberLookup, a.IdentityLookup })
            .ToListAsync(cancellationToken);
        if (earlier.Count == 0)
        {
            return [];
        }

        var ids = earlier.Select(a => a.Id).ToList();
        var decisions = await session.Query<Decision>().Where(d => ids.Contains(d.ApplicationId))
            .Select(d => new { d.ApplicationId, d.Outcome, d.Stage, d.DecidedAt }).ToListAsync(cancellationToken);
        var revoked = (await session.Query<Authorisation>().Where(a => ids.Contains(a.ApplicationId) && a.Status == AuthorisationStatus.Revoked)
            .Select(a => a.ApplicationId).ToListAsync(cancellationToken)).ToHashSet();
        return decisions.GroupBy(d => d.ApplicationId)
            .Select(g => g.OrderByDescending(d => d.DecidedAt).First())
            .Select(d =>
            {
                var a = earlier.Single(e => e.Id == d.ApplicationId);
                var byDocument = a.DocumentNumberLookup == document;
                var byIdentity = identity is not null && a.IdentityLookup == identity;
                return new PreviousDecisionView(a.ApplicationNumber, a.ProductCode, d.Outcome, d.Stage, d.DecidedAt, byDocument && byIdentity ? "both" : byDocument ? "document" : "identity", revoked.Contains(a.Id));
            })
            .OrderByDescending(v => v.DecidedAt)
            .Take(MaxShown)
            .ToList();
    }

    /// <summary>The history.* facts of a list (ADR-063): whether the person was refused or granted here before, and how often refused.</summary>
    public static IEnumerable<KeyValuePair<string, string?>> Facts(IReadOnlyList<PreviousDecisionView> previous)
    {
        var refusals = previous.Count(p => p.Outcome == DecisionOutcome.Refuse);
        yield return new(WorkflowFacts.PreviouslyRefused, refusals > 0 ? "true" : "false");
        yield return new(WorkflowFacts.PreviouslyGranted, previous.Any(p => p.Outcome == DecisionOutcome.Grant) ? "true" : "false");
        yield return new(WorkflowFacts.PreviousRefusals, refusals.ToString(CultureInfo.InvariantCulture));
        yield return new(WorkflowFacts.PreviouslyRevoked, previous.Any(p => p.Revoked) ? "true" : "false");
    }
}
