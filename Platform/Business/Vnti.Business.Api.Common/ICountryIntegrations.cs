namespace Vnti.Business.Api.Common;

/// <summary>
/// One member country's adapters to outside systems (ADR-032 A1, ADR-044): payment, identity verification (civil ID
/// or KYC), screening, SLTD, border system, national ETA system, notifications, financial evidence and the card
/// bureau, for its National Node and its traveller home service. Implemented once per country in its Business host,
/// <c>Vnti.Business.&lt;Country&gt;</c> (for example Vnti.Business.Jamaica). A port the country does not register keeps
/// the simulator adapter.
/// </summary>
public interface ICountryIntegrations
{
    /// <summary>ISO 3166-1 alpha-2 code of the country, as in Deployment:CountryCode.</summary>
    string Country { get; }

    /// <summary>Called once for each of the country's deployments (<see cref="CountryIntegrationBuilder.Deployment"/>).</summary>
    void Register(CountryIntegrationBuilder builder);
}
