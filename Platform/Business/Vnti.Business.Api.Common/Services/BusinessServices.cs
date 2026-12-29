using Grpc.Core;
using Vnti.Business.Api.Common.Hosting;
using Vnti.Core.Services.Providers;
using V1 = Vnti.Contracts.Business.V1;

namespace Vnti.Business.Api.Common.Services;

// The gRPC services of a Business host (ADR-044). Each one maps the message, calls the port registered for the
// calling deployment and maps the answer back. No logic of its own: an adapter's result or exception travels as is.

public sealed class ScreeningService : V1.Screening.ScreeningBase
{
    public override async Task<V1.ScreeningOutcome> Screen(V1.ScreeningRequest request, ServerCallContext context) =>
        BusinessMapping.ToMessage(await context.Port<IScreeningProvider>().ScreenAsync(BusinessMapping.FromMessage(request), context.CancellationToken));
}

public sealed class SltdService : V1.Sltd.SltdBase
{
    public override async Task<V1.CheckResult> Check(V1.DocumentCheckRequest request, ServerCallContext context) =>
        BusinessMapping.ToMessage(await context.Port<ISltdProvider>().CheckAsync(new DocumentCheckRequest(request.IssuingCountry, request.DocumentType, request.DocumentNumber), context.CancellationToken));
}

public sealed class BorderSystemService : V1.BorderSystem.BorderSystemBase
{
    public override async Task<V1.Reference> Publish(V1.BorderAuthorisationRecord request, ServerCallContext context) =>
        new() { Value = await context.Port<IBorderSystemProvider>().PublishAsync(BusinessMapping.FromMessage(request), context.CancellationToken) };
}

public sealed class NationalAuthorisationService : V1.NationalAuthorisation.NationalAuthorisationBase
{
    public override async Task<V1.Reference> Register(V1.NationalAuthorisationRecord request, ServerCallContext context) =>
        new() { Value = await context.Port<INationalAuthorisationProvider>().RegisterAsync(BusinessMapping.FromMessage(request), context.CancellationToken) };
}

public sealed class IdentitySessionService : V1.IdentitySessions.IdentitySessionsBase
{
    public override async Task<V1.IdentitySession> Start(V1.IdentitySessionRequest request, ServerCallContext context)
    {
        var session = await context.Port<IIdentitySessionProvider>().StartAsync(BusinessMapping.FromMessage(request), context.CancellationToken);
        return new V1.IdentitySession { SessionId = session.SessionId, SessionUrl = session.SessionUrl.ToString() };
    }
}

public sealed class PaymentService : V1.Payments.PaymentsBase
{
    public override async Task<V1.Checkout> CreateCheckout(V1.CheckoutRequest request, ServerCallContext context)
    {
        var checkout = await context.Port<IPaymentProvider>().CreateCheckoutAsync(BusinessMapping.FromMessage(request), context.CancellationToken);
        return new V1.Checkout { CheckoutId = checkout.CheckoutId, CheckoutUrl = checkout.CheckoutUrl.ToString() };
    }

    public override async Task<V1.Reference> Refund(V1.RefundRequest request, ServerCallContext context) =>
        new() { Value = await context.Port<IPaymentProvider>().RefundAsync(new RefundRequest(request.CheckoutId, BusinessMapping.Decimal(request.Amount), request.Currency, request.IdempotencyKey), context.CancellationToken) };

    public override async Task<V1.SettlementRecords> Settlement(V1.SettlementRequest request, ServerCallContext context)
    {
        var records = await context.Port<IPaymentProvider>().SettlementAsync(BusinessMapping.Instant(request.From), BusinessMapping.Instant(request.To), context.CancellationToken);
        var message = new V1.SettlementRecords();
        message.Records.AddRange(records.Select(BusinessMapping.ToMessage));
        return message;
    }
}

public sealed class IdentityVerificationService : V1.IdentityVerification.IdentityVerificationBase
{
    public override async Task<V1.IdentityVerificationResult> Verify(V1.IdentityVerificationRequest request, ServerCallContext context) =>
        BusinessMapping.ToMessage(await context.Port<IIdentityVerificationProvider>().VerifyAsync(request.ProviderId, BusinessMapping.FromMessage(request), context.CancellationToken));

    public override async Task<V1.PortraitResult> Portrait(V1.PortraitRequest request, ServerCallContext context)
    {
        var portrait = await context.Port<IIdentityVerificationProvider>().PortraitAsync(request.ProviderId, request.Picture.ToByteArray(), context.CancellationToken);
        return portrait is null ? new V1.PortraitResult() : new V1.PortraitResult { Portrait = Google.Protobuf.ByteString.CopyFrom(portrait) };
    }
}

public sealed class NotificationService : V1.Notifications.NotificationsBase
{
    public override async Task<V1.Empty> Send(V1.NotificationMessage request, ServerCallContext context)
    {
        await context.Port<INotificationProvider>().SendAsync(request.To, request.Subject, request.Body, context.CancellationToken);
        return new V1.Empty();
    }
}

public sealed class FinancialEvidenceService : V1.FinancialEvidence.FinancialEvidenceBase
{
    public override async Task<V1.FinancialExtraction> AnalyseDocument(V1.FinancialDocument request, ServerCallContext context) =>
        BusinessMapping.ToMessage(await context.Port<IFinancialEvidenceProvider>().AnalyseDocumentAsync(request.TravellerRef, request.FileName, request.MediaType, request.Content.ToByteArray(), context.CancellationToken));

    public override async Task<V1.FinancialExtraction> ReadOpenBanking(V1.OpenBankingRequest request, ServerCallContext context) =>
        BusinessMapping.ToMessage(await context.Port<IFinancialEvidenceProvider>().ReadOpenBankingAsync(request.TravellerRef, request.BankId, request.ConsentReference, context.CancellationToken));
}

public sealed class CardPrintService : V1.CardPrint.CardPrintBase
{
    public override async Task<V1.Reference> Submit(V1.CardPrintRequest request, ServerCallContext context) =>
        new() { Value = await context.Port<ICardPrintProvider>().SubmitAsync(BusinessMapping.FromMessage(request), context.CancellationToken) };

    public override async Task<V1.CardPrintState> Status(V1.Reference request, ServerCallContext context)
    {
        var state = await context.Port<ICardPrintProvider>().StatusAsync(request.Value, context.CancellationToken);
        var message = new V1.CardPrintState { Status = state.Status };
        if (state.Detail is not null)
        {
            message.Detail = state.Detail;
        }

        return message;
    }
}

/// <summary>ADR-061: the country's residence permit register.</summary>
public sealed class ResidencePermitService : V1.ResidencePermits.ResidencePermitsBase
{
    public override async Task<V1.ResidencePermitCheck> Check(V1.ResidencePermitQuery request, ServerCallContext context)
    {
        var check = await context.Port<IResidencePermitRegistry>().CheckAsync(
            new ResidencePermitQuery(request.PermitNumber, request.Nationality, BusinessMapping.Date(request.DateOfBirth), request.Surname), context.CancellationToken);
        var message = new V1.ResidencePermitCheck { Result = check.Result, Reference = check.Reference };
        if (check.ValidUntil is { } until)
        {
            message.ValidUntil = BusinessMapping.Text(until);
        }

        return message;
    }
}
