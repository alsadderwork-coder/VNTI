using Vnti.Business.Api.Common;
using Vnti.Business.Api.Common.Adapters;
using Vnti.Core.Services.Providers;

namespace Vnti.Business.CoteDIvoire;

/// <summary>
/// Côte d'Ivoire's integration services (ADR-032 A1, ADR-044 Business host, simulated member country, African initial market). Pilot: every adapter is still the simulator, at the address
/// configured for CI (Business:&lt;Integration&gt;:BaseUrl), with CI's own merchant for payments. Replace an adapter
/// here when CI contracts the real system (its payment gateway, the civil ID or KYC provider, its border system).
/// </summary>
public sealed class CoteDIvoireIntegrations : ICountryIntegrations
{
    public string Country => "CI";

    public void Register(CountryIntegrationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Identity verification at CI's home service: the national civil ID or KYC provider (ADR-030, ADR-031).
        builder.AddHttpAdapter<IIdentityVerificationProvider>(AdapterIds.Kyc, builder.BaseUrlOf("Kyc"), (http, _) => new SimulatorIdentityVerificationProvider(http));
        builder.AddHttpAdapter<INotificationProvider>(AdapterIds.Notification, builder.BaseUrlOf("Notifications"), (http, _) => new SimulatorNotificationProvider(http));
        if (builder.Deployment != CountryDeployment.Node)
        {
            // The home country's card print bureau (ADR-035).
            builder.AddHttpAdapter<ICardPrintProvider>(AdapterIds.CardPrint, builder.BaseUrlOf("CardPrint"), (http, _) => new SimulatorCardPrintProvider(http, Country));
            // The country's residence permit register, for residents who are citizens of non-member countries (ADR-061).
            builder.AddHttpAdapter<IResidencePermitRegistry>(AdapterIds.ResidencePermits, builder.BaseUrlOf("ResidencePermits"), (http, _) => new SimulatorResidencePermitRegistry(http, Country));
            return;
        }

        // CI's own merchant and gateway (ADR-032 A2).
        var merchant = builder.Settings["Payment:MerchantId"] ?? "CI";
        builder.AddHttpAdapter<IPaymentProvider>(AdapterIds.Payment, builder.BaseUrlOf("Payment"), (http, _) => new SimulatorPaymentProvider(http, merchant));
        builder.AddHttpAdapter<IBorderSystemProvider>(AdapterIds.BorderSystem, builder.BaseUrlOf("BorderSystem"), (http, _) => new SimulatorBorderSystemProvider(http));
        // CI's national ETA or eVisa system, for products linked to it (ADR-033 R2).
        builder.AddHttpAdapter<INationalAuthorisationProvider>(AdapterIds.NationalAuthorisation, builder.BaseUrlOf("NationalAuthorisation"), (http, _) => new SimulatorNationalAuthorisationProvider(http, Country));
        builder.AddHttpAdapter<IIdentitySessionProvider>(AdapterIds.IdentitySession, builder.BaseUrlOf("IdentitySession"), (http, _) => new SimulatorIdentitySessionProvider(http, Country));
        builder.AddHttpAdapter<IScreeningProvider>(AdapterIds.Screening, builder.BaseUrlOf("Screening"), (http, _) => new SimulatorScreeningProvider(http));
        builder.AddHttpAdapter<ISltdProvider>(AdapterIds.Sltd, builder.BaseUrlOf("Sltd"), (http, _) => new SimulatorSltdProvider(http));
        builder.AddHttpAdapter<IFinancialEvidenceProvider>(AdapterIds.Financial, builder.BaseUrlOf("Financial"), (http, _) => new SimulatorFinancialEvidenceProvider(http));
    }
}
