using Vnti.Business.Common;
using Vnti.Core.Services.Providers;
using Vnti.Infra.Providers;

namespace Vnti.Business.BS;

/// <summary>
/// The Bahamas' integration services (ADR-032 A1, ADR-033 D1 demo country). Pilot: every adapter is still the simulator, at the address
/// configured for BS (Business:&lt;Integration&gt;:BaseUrl), with BS's own merchant for payments. Replace an adapter
/// here when BS contracts the real system (its payment gateway, the civil ID or KYC provider, its border system).
/// </summary>
public sealed class BsIntegrations : ICountryIntegrations
{
    public string Country => "BS";

    public void Register(CountryIntegrationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Identity verification at BS's home service: the national civil ID or KYC provider (ADR-030, ADR-031).
        builder.AddHttpAdapter<IIdentityVerificationProvider>(AdapterRegistry.Kyc, builder.BaseUrlOf("Kyc"), (http, _) => new SimulatorIdentityVerificationProvider(http));
        builder.AddHttpAdapter<INotificationProvider>(AdapterRegistry.Notification, builder.BaseUrlOf("Notifications"), (http, _) => new SimulatorNotificationProvider(http));
        if (builder.Deployment != CountryDeployment.Node)
        {
            // The home country's card print bureau (ADR-035).
            builder.AddHttpAdapter<ICardPrintProvider>(AdapterRegistry.CardPrint, builder.BaseUrlOf("CardPrint"), (http, _) => new SimulatorCardPrintProvider(http, Country));
            return;
        }

        // BS's own merchant and gateway (ADR-032 A2).
        var merchant = builder.Settings["Payment:MerchantId"] ?? "BS";
        builder.AddHttpAdapter<IPaymentProvider>(AdapterRegistry.Payment, builder.BaseUrlOf("Payment"), (http, _) => new SimulatorPaymentProvider(http, merchant));
        builder.AddHttpAdapter<IBorderSystemProvider>(AdapterRegistry.BorderSystem, builder.BaseUrlOf("BorderSystem"), (http, _) => new SimulatorBorderSystemProvider(http));
        // BS's national ETA or eVisa system, for products linked to it (ADR-033 R2).
        builder.AddHttpAdapter<INationalAuthorisationProvider>(AdapterRegistry.NationalAuthorisation, builder.BaseUrlOf("NationalAuthorisation"), (http, _) => new SimulatorNationalAuthorisationProvider(http, Country));
        builder.AddHttpAdapter<IIdentitySessionProvider>(AdapterRegistry.IdentitySession, builder.BaseUrlOf("IdentitySession"), (http, _) => new SimulatorIdentitySessionProvider(http, Country));
        builder.AddHttpAdapter<IScreeningProvider>(AdapterRegistry.Screening, builder.BaseUrlOf("Screening"), (http, _) => new SimulatorScreeningProvider(http));
        builder.AddHttpAdapter<ISltdProvider>(AdapterRegistry.Sltd, builder.BaseUrlOf("Sltd"), (http, _) => new SimulatorSltdProvider(http));
        builder.AddHttpAdapter<IFinancialEvidenceProvider>(AdapterRegistry.Financial, builder.BaseUrlOf("Financial"), (http, _) => new SimulatorFinancialEvidenceProvider(http));
    }
}
