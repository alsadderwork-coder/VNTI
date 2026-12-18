using Vnti.Core.Domain.Common;
using Vnti.Core.Services.Messaging;
using Vnti.Infra.EventHandlers;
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

namespace Vnti.Infra.Settings;

/// <summary>Settings of one National Node that its services need. Bound from configuration by the host.</summary>
public sealed record NodeSettings(
    CountryCode Country,
    Uri PublicBaseUrl,
    Uri PaymentReturnUrl,
    string PaymentWebhookSecret)
{
    public string DeploymentId => $"node:{Country.Value}";

    public string CountryValue => Country.Value;

    /// <summary>
    /// The address of the node's Vnti.Api.Integration process (ADR-044), where outside systems call back (payment
    /// webhooks, identity session results) and verifiers take tokens. Defaults to <see cref="PublicBaseUrl"/> when one
    /// address fronts both processes.
    /// </summary>
    public Uri IntegrationBaseUrl { get => integrationBaseUrl ?? PublicBaseUrl; init => integrationBaseUrl = value; }

    private readonly Uri? integrationBaseUrl;

    /// <summary>The country's place in the programme (ADR-028): it takes applications, or honours fast-track lanes only.</summary>
    public CountryProgramme Programme { get; init; } = new();

    /// <summary>The legal instruments the country relies on: a go-live gate (ADR-033 R3).</summary>
    public LegalBasisRegister LegalBasis { get; init; } = new();

    /// <summary>Per home country (ADR-031): the traveller portal page the payment provider returns the browser to.</summary>
    public IReadOnlyDictionary<string, Uri> PaymentReturnUrls { get; init; } = new Dictionary<string, Uri>();

    /// <summary>The return page of the traveller's own home portal, else <see cref="PaymentReturnUrl"/>.</summary>
    public Uri PaymentReturnUrlFor(string homeDeployment) =>
        Deployments.CountryOf(homeDeployment) is { } home && PaymentReturnUrls.TryGetValue(home, out var url) ? url : PaymentReturnUrl;
}

/// <summary>
/// How a country takes part (ADR-028), from configuration section <c>Node:Programme</c>. A governance
/// setting agreed between countries, so it is deployment configuration, not a portal setting.
/// </summary>
/// <summary>
/// ADR-061 decision 6 (was ADR-034's first-visit policy): fast-track lanes for a traveller who is partially verified
/// for this country. Default no: such a traveller is granted without fast-track lanes and lane enrolment is refused.
/// Whether the country accepts them at all is a portal setting (acceptPartiallyVerified).
/// </summary>
public sealed class PartialVerificationPolicy
{
    public bool FastTrack { get; set; }
}

public sealed class CountryProgramme
{
    public string Participation { get; set; } = ParticipationTiers.Full;

    /// <summary>The country attests its own citizens on request (needs <see cref="NationalityCode"/>).</summary>
    public bool HomeAttestation { get; set; }

    /// <summary>ICAO alpha-3 code on the country's passports, for example JAM.</summary>
    public string? NationalityCode { get; set; }

    /// <summary>ADR-051 decision 1: this country's traveller portal, published so other members' portals can send people there.</summary>
    public string? TravellerPortalUrl { get; set; }

    /// <summary>Public description of the fast-track lanes the country provides (airports, entry and exit).</summary>
    public string? FastTrackLanes { get; set; }

    /// <summary>Longest validity of a home attestation, in days (five years at most, never past the passport).</summary>
    public int HomeAttestationMaxDays { get; set; } = 1826;

    /// <summary>
    /// Member countries (deployment country codes) whose lane credentials this country admits to its own
    /// fast-track lanes (ADR-033 R5). One-directional, agreed bilaterally, never implied by bloc membership.
    /// </summary>
    public List<string> LaneRecognition { get; set; } = [];

    /// <summary>What a traveller partially verified for this country may get here (ADR-061, ADR-034 decision 4).</summary>
    public PartialVerificationPolicy PartiallyVerified { get; set; } = new();

    public bool TakesApplications => Participation == ParticipationTiers.Full;

    public bool RecognisesLanesOf(string country) => LaneRecognition.Contains(country, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (!ParticipationTiers.IsKnown(Participation))
        {
            problems.Add("Node:Programme:Participation must be full or lanesOnly");
        }

        if (HomeAttestation && (NationalityCode is not { Length: 3 } || !NationalityCode.All(char.IsAsciiLetterUpper)))
        {
            problems.Add("Node:Programme:NationalityCode must be an ICAO alpha-3 code when HomeAttestation is on");
        }

        if (LaneRecognition.Any(c => c is not { Length: 2 } || !c.All(char.IsAsciiLetter)))
        {
            problems.Add("Node:Programme:LaneRecognition lists member country codes of two letters");
        }

        if (HomeAttestationMaxDays is < 1 or > 1826)
        {
            problems.Add("Node:Programme:HomeAttestationMaxDays must be between 1 and 1826");
        }

        return problems;
    }
}

/// <summary>
/// The legal instruments a country relies on (ADR-033 R3), from configuration section <c>Node:LegalBasis</c>.
/// A go-live gate: no product is published while the core instruments are missing or while a member in
/// the member list has no data exchange instrument, and intake refuses homes without one. Each value is a
/// citation the country's counsel recorded (instrument, article); development values say they are synthetic.
/// </summary>
public sealed class LegalBasisRegister
{
    public const string Section = "Node:LegalBasis";

    /// <summary>Instrument that allows enrolling travellers and processing their applications.</summary>
    public string? Enrolment { get; set; }

    /// <summary>Instrument that sets how long case and movement data is kept.</summary>
    public string? Retention { get; set; }

    /// <summary>Instrument that allows personal data to cross the border to other members.</summary>
    public string? CrossBorderTransfer { get; set; }

    /// <summary>Per other member country (two-letter deployment code): the data exchange instrument, such as a bilateral agreement.</summary>
    public Dictionary<string, string> Exchange { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// ADR-041 decision 5: per member country, the instrument that allows asking its home service to re-confirm a
    /// traveller's record before a trip. Without one the consultIssuer activity answers unavailable. Not a go-live gate.
    /// </summary>
    public Dictionary<string, string> TripReconfirmation { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool HasTripReconfirmationWith(string? country) => country is not null && TripReconfirmation.Any(e => string.Equals(e.Key, country, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(e.Value));

    public bool HasExchangeWith(string country) => Exchange.Any(e => string.Equals(e.Key, country, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(e.Value));

    /// <summary>What blocks go-live, given the other member countries in the member list.</summary>
    public IReadOnlyList<string> GoLiveProblems(IEnumerable<string> otherMembers)
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(Enrolment))
        {
            problems.Add("no enrolment instrument");
        }

        if (string.IsNullOrWhiteSpace(Retention))
        {
            problems.Add("no retention instrument");
        }

        if (string.IsNullOrWhiteSpace(CrossBorderTransfer))
        {
            problems.Add("no cross-border transfer instrument");
        }

        foreach (var member in otherMembers.Order(StringComparer.Ordinal).Where(m => !HasExchangeWith(m)))
        {
            problems.Add($"no data exchange instrument with {member}");
        }

        return problems;
    }
}

/// <summary>What administrators see of the register (ADR-033 R3).</summary>
public sealed record LegalBasisView(string? Enrolment, string? Retention, string? CrossBorderTransfer, IReadOnlyDictionary<string, string> Exchange, IReadOnlyList<string> Members, IReadOnlyList<string> GoLiveProblems);
