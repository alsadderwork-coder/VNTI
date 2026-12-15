namespace Vnti.Business.Common;

/// <summary>
/// One member country's integration services (ADR-032 A1): the adapters its node and its home service use for
/// payment, identity verification (civil ID or KYC), screening, SLTD, border system, notifications and financial
/// evidence. Implemented once per country in <c>Vnti.Business.&lt;CC&gt;</c>. Registrations made here replace the
/// default simulator adapters for that port; a port the country does not register keeps the default.
/// </summary>
public interface ICountryIntegrations
{
    /// <summary>ISO 3166-1 alpha-2 code of the country, as in Deployment:CountryCode.</summary>
    string Country { get; }

    void Register(CountryIntegrationBuilder builder);
}
