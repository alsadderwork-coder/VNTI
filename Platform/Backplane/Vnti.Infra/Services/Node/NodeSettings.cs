using Vnti.Core.Domain.Shared;
using Vnti.Core.Services.Messaging;

namespace Vnti.Infra.Services.Node;

/// <summary>Settings of one National Node that its services need. Bound from configuration by the host.</summary>
public sealed record NodeSettings(
    CountryCode Country,
    Uri PublicBaseUrl,
    Uri PaymentReturnUrl,
    string PaymentWebhookSecret)
{
    public string DeploymentId => $"node:{Country.Value}";

    public string CountryValue => Country.Value;

    /// <summary>The country's place in the programme (ADR-028): it takes applications, or honours fast-track lanes only.</summary>
    public CountryProgramme Programme { get; init; } = new();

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
public sealed class CountryProgramme
{
    public string Participation { get; set; } = ParticipationTiers.Full;

    /// <summary>The country attests its own citizens on request (needs <see cref="NationalityCode"/>).</summary>
    public bool HomeAttestation { get; set; }

    /// <summary>ICAO alpha-3 code on the country's passports, for example SAU.</summary>
    public string? NationalityCode { get; set; }

    /// <summary>Public description of the fast-track lanes the country provides (airports, entry and exit).</summary>
    public string? FastTrackLanes { get; set; }

    /// <summary>Longest validity of a home attestation, in days (five years at most, never past the passport).</summary>
    public int HomeAttestationMaxDays { get; set; } = 1826;

    public bool TakesApplications => Participation == ParticipationTiers.Full;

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

        if (HomeAttestationMaxDays is < 1 or > 1826)
        {
            problems.Add("Node:Programme:HomeAttestationMaxDays must be between 1 and 1826");
        }

        return problems;
    }
}
