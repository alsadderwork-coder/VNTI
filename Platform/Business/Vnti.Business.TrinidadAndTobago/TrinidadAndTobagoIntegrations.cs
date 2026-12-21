using Vnti.Business.Api.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Vnti.Business.Api.Common.Adapters;
using Vnti.Business.TrinidadAndTobago.Screening;
using Vnti.Core.Services.Providers;

namespace Vnti.Business.TrinidadAndTobago;

/// <summary>
/// Trinidad and Tobago's integration services (ADR-032 A1, ADR-044 Business host). Pilot: every adapter except screening is still the simulator, at the address
/// configured for TT (Business:&lt;Integration&gt;:BaseUrl), with TT's own merchant for payments. Replace an adapter
/// here when TT contracts the real system (its payment gateway, the civil ID or KYC provider, its border system).
/// </summary>
public sealed class TrinidadAndTobagoIntegrations : ICountryIntegrations
{
    public string Country => "TT";

    public void Register(CountryIntegrationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Identity verification at TT's home service: the national civil ID or KYC provider (ADR-030, ADR-031).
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

        // TT's own merchant and gateway (ADR-032 A2).
        var merchant = builder.Settings["Payment:MerchantId"] ?? "TT";
        builder.AddHttpAdapter<IPaymentProvider>(AdapterIds.Payment, builder.BaseUrlOf("Payment"), (http, _) => new SimulatorPaymentProvider(http, merchant));
        builder.AddHttpAdapter<IBorderSystemProvider>(AdapterIds.BorderSystem, builder.BaseUrlOf("BorderSystem"), (http, _) => new SimulatorBorderSystemProvider(http));
        // TT's national ETA or eVisa system, for products linked to it (ADR-033 R2).
        builder.AddHttpAdapter<INationalAuthorisationProvider>(AdapterIds.NationalAuthorisation, builder.BaseUrlOf("NationalAuthorisation"), (http, _) => new SimulatorNationalAuthorisationProvider(http, Country));
        builder.AddHttpAdapter<IIdentitySessionProvider>(AdapterIds.IdentitySession, builder.BaseUrlOf("IdentitySession"), (http, _) => new SimulatorIdentitySessionProvider(http, Country));
        // Worked sample (synthetic contract): TT screens against its own watchlist service (docs/development/country-adapter-sample.md).
        var credentials = new TrinidadWatchlistCredentials(builder.Settings["Screening:ClientId"], builder.Settings["Screening:ClientSecret"]);
        builder.AddHttpAdapter<IScreeningProvider>(AdapterIds.Screening, builder.BaseUrlOf("Screening"), (http, sp) =>
            new TrinidadWatchlistProvider(http, credentials, sp.GetRequiredService<ILogger<TrinidadWatchlistProvider>>()));
        builder.AddHttpAdapter<ISltdProvider>(AdapterIds.Sltd, builder.BaseUrlOf("Sltd"), (http, _) => new SimulatorSltdProvider(http));
        builder.AddHttpAdapter<IFinancialEvidenceProvider>(AdapterIds.Financial, builder.BaseUrlOf("Financial"), (http, _) => new SimulatorFinancialEvidenceProvider(http));
    }
}
