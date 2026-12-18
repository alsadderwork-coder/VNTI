using Vnti.Core.Services.Providers;

namespace Vnti.Business.Api.Common.Adapters;

/// <summary>
/// The simulator adapter for every port and both deployments (synthetic data only, CLAUDE.md section 4). Registered
/// before the country project, which replaces the ports it has contracted.
/// </summary>
public static class DefaultAdapters
{
    public static void Register(CountryIntegrationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var simulators = builder.SimulatorBaseUrl;
        builder.AddHttpAdapter<IScreeningProvider>(AdapterIds.Screening, simulators, (http, _) => new SimulatorScreeningProvider(http));
        builder.AddHttpAdapter<ISltdProvider>(AdapterIds.Sltd, simulators, (http, _) => new SimulatorSltdProvider(http));
        builder.AddHttpAdapter<IIdentityVerificationProvider>(AdapterIds.Kyc, simulators, (http, _) => new SimulatorIdentityVerificationProvider(http));
        builder.AddHttpAdapter<IFinancialEvidenceProvider>(AdapterIds.Financial, simulators, (http, _) => new SimulatorFinancialEvidenceProvider(http));
        builder.AddHttpAdapter<INotificationProvider>(AdapterIds.Notification, simulators, (http, _) => new SimulatorNotificationProvider(http));
        builder.AddHttpAdapter<IPaymentProvider>(AdapterIds.Payment, simulators, (http, _) => new SimulatorPaymentProvider(http, builder.Country));
        builder.AddHttpAdapter<IBorderSystemProvider>(AdapterIds.BorderSystem, simulators, (http, _) => new SimulatorBorderSystemProvider(http));
        builder.AddHttpAdapter<INationalAuthorisationProvider>(AdapterIds.NationalAuthorisation, simulators, (http, _) => new SimulatorNationalAuthorisationProvider(http, builder.Country));
        builder.AddHttpAdapter<IIdentitySessionProvider>(AdapterIds.IdentitySession, simulators, (http, _) => new SimulatorIdentitySessionProvider(http, builder.Country));
        builder.AddHttpAdapter<ICardPrintProvider>(AdapterIds.CardPrint, simulators, (http, _) => new SimulatorCardPrintProvider(http, builder.Country));
        builder.AddHttpAdapter<IResidencePermitRegistry>(AdapterIds.ResidencePermits, simulators, (http, _) => new SimulatorResidencePermitRegistry(http, builder.Country));
    }
}
