using Vnti.Business.Api.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Vnti.Business.Api.Common.Adapters;
using Vnti.Business.Jordan.Screening;
using Vnti.Core.Services.Providers;

namespace Vnti.Business.Jordan;

/// <summary>
/// Jordan's integration services (ADR-032 A1, ADR-044 Business host, ADR-050 simulated member country). Pilot: every adapter except screening is still the simulator, at the address
/// configured for JO (Business:&lt;Integration&gt;:BaseUrl), with JO's own merchant for payments. Replace an adapter
/// here when JO contracts the real system (its payment gateway, the civil ID or KYC provider, its border system).
/// </summary>
public sealed class JordanIntegrations : ICountryIntegrations
{
    public string Country => "JO";

    public void Register(CountryIntegrationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Identity verification at JO's home service: the national civil ID or KYC provider (ADR-030, ADR-031).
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

        // JO's own merchant and gateway (ADR-032 A2).
        var merchant = builder.Settings["Payment:MerchantId"] ?? "JO";
        builder.AddHttpAdapter<IPaymentProvider>(AdapterIds.Payment, builder.BaseUrlOf("Payment"), (http, _) => new SimulatorPaymentProvider(http, merchant));
        builder.AddHttpAdapter<IBorderSystemProvider>(AdapterIds.BorderSystem, builder.BaseUrlOf("BorderSystem"), (http, _) => new SimulatorBorderSystemProvider(http));
        // JO's national ETA or eVisa system, for products linked to it (ADR-033 R2).
        builder.AddHttpAdapter<INationalAuthorisationProvider>(AdapterIds.NationalAuthorisation, builder.BaseUrlOf("NationalAuthorisation"), (http, _) => new SimulatorNationalAuthorisationProvider(http, Country));
        builder.AddHttpAdapter<IIdentitySessionProvider>(AdapterIds.IdentitySession, builder.BaseUrlOf("IdentitySession"), (http, _) => new SimulatorIdentitySessionProvider(http, Country));
        // Worked sample (synthetic contract): JO screens against its own watchlist service instead of the generic simulator.
        // See docs/development/country-adapter-sample.md for how to replace any other adapter the same way.
        var watchlist = JordanWatchlistOptions.From(builder.Settings["Screening:ApiKey"], builder.Settings["Screening:Lists"]);
        builder.AddHttpAdapter<IScreeningProvider>(AdapterIds.Screening, builder.BaseUrlOf("Screening"), (http, sp) =>
            new JordanWatchlistScreeningProvider(http, watchlist, sp.GetRequiredService<ILogger<JordanWatchlistScreeningProvider>>()));
        builder.AddHttpAdapter<ISltdProvider>(AdapterIds.Sltd, builder.BaseUrlOf("Sltd"), (http, _) => new SimulatorSltdProvider(http));
        builder.AddHttpAdapter<IFinancialEvidenceProvider>(AdapterIds.Financial, builder.BaseUrlOf("Financial"), (http, _) => new SimulatorFinancialEvidenceProvider(http));
    }
}
