using System.Globalization;
using System.Text.Json;
using Google.Protobuf;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Financial;
using Vnti.Core.Services.Providers;
using V1 = Vnti.Contracts.Business.V1;

namespace Vnti.Infra.Integration.Business;

// The provider ports as this deployment sees them (ADR-044): each one calls the country's Business host over gRPC,
// where the country's adapter (or the simulator) calls the outside system. Services and the workflow runtime use the
// ports unchanged.

public sealed class BusinessScreeningClient(V1.Screening.ScreeningClient client, BusinessCalls calls) : IScreeningProvider
{
    public async Task<ScreeningOutcome> ScreenAsync(ScreeningRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            var message = new V1.ScreeningRequest { SubjectRef = request.SubjectRef, GivenNames = request.GivenNames, Surname = request.Surname, DateOfBirth = BusinessText.Of(request.DateOfBirth), Nationality = request.Nationality };
            var outcome = await calls.CallAsync(AdapterIds.Screening, options => client.ScreenAsync(message, options), cancellationToken);
            return new ScreeningOutcome(
                BusinessText.Check(outcome.Result),
                outcome.Sources.Select(s => new ScreeningSourceStatus(s.Source, Enum.Parse<ScreeningSourceKind>(s.Kind), s.HasListVersion ? s.ListVersion : null, s.Available)).ToList(),
                outcome.Hits.Select(h => new ScreeningHitData(h.Source, Enum.Parse<ScreeningSourceKind>(h.SourceKind), h.ListVersion, h.MatchType, BusinessText.Decimal(h.Confidence), h.MatchAttributes)).ToList());
        }
        catch (Exception e) when (BusinessText.IsUnavailable(e, cancellationToken))
        {
            // Unavailable never means clear (as the in-process adapter answered when the provider was down).
            return new ScreeningOutcome(new CheckResult(Core.Services.Catalogue.CheckKinds.Screening, CheckStatus.Unavailable, CheckResultCodes.Unavailable, null), [], []);
        }
    }
}

public sealed class BusinessSltdClient(V1.Sltd.SltdClient client, BusinessCalls calls) : ISltdProvider
{
    public async Task<CheckResult> CheckAsync(DocumentCheckRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            var message = new V1.DocumentCheckRequest { IssuingCountry = request.IssuingCountry, DocumentType = request.DocumentType, DocumentNumber = request.DocumentNumber };
            return BusinessText.Check(await calls.CallAsync(AdapterIds.Sltd, options => client.CheckAsync(message, options), cancellationToken));
        }
        catch (Exception e) when (BusinessText.IsUnavailable(e, cancellationToken))
        {
            return new CheckResult(Core.Services.Catalogue.CheckKinds.Sltd, CheckStatus.Unavailable, CheckResultCodes.Unavailable, null);
        }
    }
}

public sealed class BusinessBorderSystemClient(V1.BorderSystem.BorderSystemClient client, BusinessCalls calls) : IBorderSystemProvider
{
    public async Task<string> PublishAsync(BorderAuthorisationRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        var message = new V1.BorderAuthorisationRecord
        {
            AuthorisationNumber = record.AuthorisationNumber, Revision = record.Revision, Status = record.Status, ProductCode = record.ProductCode,
            ValidFrom = BusinessText.Of(record.ValidFrom), ValidUntil = BusinessText.Of(record.ValidUntil), MaxStayDays = record.MaxStayDays,
            DocumentType = record.DocumentType, DocumentIssuingCountry = record.DocumentIssuingCountry, DocumentNumber = record.DocumentNumber,
            Nationality = record.Nationality, FastTrack = record.FastTrack,
        };
        return (await calls.CallAsync(AdapterIds.BorderSystem, options => client.PublishAsync(message, options), cancellationToken)).Value;
    }
}

public sealed class BusinessNationalAuthorisationClient(V1.NationalAuthorisation.NationalAuthorisationClient client, BusinessCalls calls) : INationalAuthorisationProvider
{
    public async Task<string> RegisterAsync(NationalAuthorisationRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        var message = new V1.NationalAuthorisationRecord
        {
            AuthorisationNumber = record.AuthorisationNumber, Revision = record.Revision, Status = record.Status, ProductCode = record.ProductCode,
            ValidFrom = BusinessText.Of(record.ValidFrom), ValidUntil = BusinessText.Of(record.ValidUntil),
            DocumentType = record.DocumentType, DocumentIssuingCountry = record.DocumentIssuingCountry, DocumentNumber = record.DocumentNumber, Nationality = record.Nationality,
        };
        return (await calls.CallAsync(AdapterIds.NationalAuthorisation, options => client.RegisterAsync(message, options), cancellationToken)).Value;
    }
}

public sealed class BusinessIdentitySessionClient(V1.IdentitySessions.IdentitySessionsClient client, BusinessCalls calls) : IIdentitySessionProvider
{
    public async Task<IdentitySession> StartAsync(IdentitySessionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var message = new V1.IdentitySessionRequest
        {
            Reference = request.Reference, DocumentType = request.DocumentType, IssuingCountry = request.IssuingCountry, DocumentNumber = request.DocumentNumber,
            GivenNames = request.GivenNames, Surname = request.Surname, DateOfBirth = BusinessText.Of(request.DateOfBirth), Nationality = request.Nationality,
            ResultUrl = request.ResultUrl.ToString(),
        };
        var session = await calls.CallAsync(AdapterIds.IdentitySession, options => client.StartAsync(message, options), cancellationToken);
        return new IdentitySession(session.SessionId, new Uri(session.SessionUrl));
    }
}

public sealed class BusinessPaymentClient(V1.Payments.PaymentsClient client, BusinessCalls calls) : IPaymentProvider
{
    public async Task<Checkout> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var message = new V1.CheckoutRequest
        {
            OrderId = request.OrderId.ToString(), Amount = BusinessText.Of(request.Amount), Currency = request.Currency, Description = request.Description,
            ReturnUrl = request.ReturnUrl.ToString(), WebhookUrl = request.WebhookUrl.ToString(),
        };
        var checkout = await calls.CallAsync(AdapterIds.Payment, options => client.CreateCheckoutAsync(message, options), cancellationToken);
        return new Checkout(checkout.CheckoutId, new Uri(checkout.CheckoutUrl));
    }

    public async Task<string> RefundAsync(RefundRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var message = new V1.RefundRequest { CheckoutId = request.CheckoutId, Amount = BusinessText.Of(request.Amount), Currency = request.Currency, IdempotencyKey = request.IdempotencyKey };
        return (await calls.CallAsync(AdapterIds.Payment, options => client.RefundAsync(message, options), cancellationToken)).Value;
    }

    public async Task<IReadOnlyList<ProviderPaymentRecord>> SettlementAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var message = new V1.SettlementRequest { From = BusinessText.Of(from), To = BusinessText.Of(to) };
        var records = await calls.CallAsync(AdapterIds.Payment, options => client.SettlementAsync(message, options), cancellationToken);
        return records.Records.Select(r => new ProviderPaymentRecord(r.CheckoutId, Guid.Parse(r.OrderId), r.Status, BusinessText.Decimal(r.Amount), r.Currency, BusinessText.Decimal(r.Refunded), r.ChargedBack)).ToList();
    }
}

public sealed class BusinessIdentityVerificationClient(V1.IdentityVerification.IdentityVerificationClient client, BusinessCalls calls) : IIdentityVerificationProvider
{
    public async Task<IdentityVerificationResult> VerifyAsync(string providerId, IdentityVerificationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var message = new V1.IdentityVerificationRequest
        {
            ProviderId = providerId, TravellerRef = request.TravellerRef, DocumentType = request.DocumentType, IssuingCountry = request.IssuingCountry,
            DocumentNumber = request.DocumentNumber, GivenNames = request.GivenNames, Surname = request.Surname, DateOfBirth = BusinessText.Of(request.DateOfBirth),
            FaceToken = request.FaceToken,
        };
        message.AdditionalCaptures.AddRange((request.AdditionalCaptures ?? []).Select(c => new V1.BiometricCapture { Modality = c.Modality, Token = c.Token }));
        if (request.PreviousDocument is { } previous)
        {
            message.PreviousDocument = new V1.PreviousDocument { DocumentType = previous.DocumentType, IssuingCountry = previous.IssuingCountry, DocumentNumber = previous.DocumentNumber };
        }

        if (request.ReferencePortrait is { } portrait)
        {
            message.ReferencePortrait = ByteString.CopyFrom(portrait);
            message.PrintedPortrait = request.PrintedPortrait;
        }

        var result = await calls.CallAsync(AdapterIds.Kyc, options => client.VerifyAsync(message, options), cancellationToken);
        return new IdentityVerificationResult(
            result.Provider,
            result.ChipStatus,
            result.Evidence.Select(e => new ProviderEvidence(
                e.Kind, e.Outcome, e.HasConfidence ? BusinessText.Decimal(e.Confidence) : null, e.Reference,
                e.HasModality ? e.Modality : null, e.HasMethod ? e.Method : null, e.HasQuality ? BusinessText.Decimal(e.Quality) : null, e.HasReasonCode ? e.ReasonCode : null)).ToList(),
            result.Chip is { } chip ? new ChipReadData(chip.Sod, chip.DataGroups.ToDictionary(g => g.Key, g => g.Value)) : null,
            result.HasPassportPhoto || result.HasLivePhoto
                ? new IdentityPhotos(result.HasPassportPhoto ? result.PassportPhoto.ToByteArray() : null, result.HasLivePhoto ? result.LivePhoto.ToByteArray() : null)
                : null);
    }

    public async Task<byte[]?> PortraitAsync(string providerId, byte[] picture, CancellationToken cancellationToken)
    {
        var message = new V1.PortraitRequest { ProviderId = providerId, Picture = ByteString.CopyFrom(picture) };
        var result = await calls.CallAsync(AdapterIds.Kyc, options => client.PortraitAsync(message, options), cancellationToken);
        return result.HasPortrait ? result.Portrait.ToByteArray() : null;
    }
}

public sealed class BusinessNotificationClient(V1.Notifications.NotificationsClient client, BusinessCalls calls) : INotificationProvider
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken)
    {
        var message = new V1.NotificationMessage { To = to, Subject = subject, Body = body };
        await calls.CallAsync(AdapterIds.Notification, options => client.SendAsync(message, options), cancellationToken);
    }
}

public sealed class BusinessFinancialEvidenceClient(V1.FinancialEvidence.FinancialEvidenceClient client, BusinessCalls calls) : IFinancialEvidenceProvider
{
    public async Task<FinancialExtraction> AnalyseDocumentAsync(string travellerRef, string fileName, string mediaType, byte[] content, CancellationToken cancellationToken)
    {
        var message = new V1.FinancialDocument { TravellerRef = travellerRef, FileName = fileName, MediaType = mediaType, Content = ByteString.CopyFrom(content) };
        return FromMessage(await calls.CallAsync(AdapterIds.Financial, options => client.AnalyseDocumentAsync(message, options), cancellationToken));
    }

    public async Task<FinancialExtraction> ReadOpenBankingAsync(string travellerRef, string bankId, string consentReference, CancellationToken cancellationToken)
    {
        var message = new V1.OpenBankingRequest { TravellerRef = travellerRef, BankId = bankId, ConsentReference = consentReference };
        return FromMessage(await calls.CallAsync(AdapterIds.Financial, options => client.ReadOpenBankingAsync(message, options), cancellationToken));
    }

    private static FinancialExtraction FromMessage(V1.FinancialExtraction m) => new(
        m.DocumentClass,
        BusinessText.Decimal(m.ClassConfidence),
        m.Method,
        m.Provider,
        m.Fields.Select(f => new ExtractedField(f.Name, f.Value, BusinessText.Decimal(f.Confidence), f.HasPage ? f.Page : null, f.Source)).ToList(),
        m.Transactions.Select(t => new ExtractedTransaction(
            BusinessText.Date(t.Date), t.Description, BusinessText.Decimal(t.Amount), t.Currency,
            t.HasRunningBalance ? BusinessText.Decimal(t.RunningBalance) : null, BusinessText.Decimal(t.Confidence), t.HasPage ? t.Page : null)).ToList(),
        m.PagesPresent.ToList(),
        m.HasPageCount ? m.PageCount : null,
        m.AuthenticityIndicators.ToList(),
        m.SourceVerified);
}

public sealed class BusinessCardPrintClient(V1.CardPrint.CardPrintClient client, BusinessCalls calls) : ICardPrintProvider
{
    public async Task<string> SubmitAsync(CardPrintRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var message = new V1.CardPrintRequest
        {
            CardNumber = request.CardNumber, CardVersion = request.CardVersion, HomeCountry = request.HomeCountry, GivenNames = request.GivenNames,
            Surname = request.Surname, DateOfBirth = BusinessText.Of(request.DateOfBirth), Nationality = request.Nationality, DocumentNumber = request.DocumentNumber,
            ValidUntil = BusinessText.Of(request.ValidUntil),
        };
        if (request.DocumentExpiresOn is { } expires)
        {
            message.DocumentExpiresOn = BusinessText.Of(expires);
        }

        if (request.Delivery is { } to)
        {
            message.Delivery = new V1.CardDelivery { AddressLine1 = to.AddressLine1, City = to.City, Country = to.Country, Phone = to.Phone };
            if (to.AddressLine2 is { } line2)
            {
                message.Delivery.AddressLine2 = line2;
            }

            if (to.Region is { } region)
            {
                message.Delivery.Region = region;
            }

            if (to.PostalCode is { } postalCode)
            {
                message.Delivery.PostalCode = postalCode;
            }
        }

        message.Destinations.AddRange(request.Destinations.Select(d => new V1.CardPrintDestination { Country = d.Country, ValidUntil = BusinessText.Of(d.ValidUntil) }));
        return (await calls.CallAsync(AdapterIds.CardPrint, options => client.SubmitAsync(message, options), cancellationToken)).Value;
    }

    public async Task<CardPrintState> StatusAsync(string reference, CancellationToken cancellationToken)
    {
        var state = await calls.CallAsync(AdapterIds.CardPrint, options => client.StatusAsync(new V1.Reference { Value = reference }, options), cancellationToken);
        return new CardPrintState(state.Status, state.HasDetail ? state.Detail : null);
    }
}

/// <summary>ADR-061: the country's residence permit register, through its Business host.</summary>
public sealed class BusinessResidencePermitClient(V1.ResidencePermits.ResidencePermitsClient client, BusinessCalls calls) : IResidencePermitRegistry
{
    public async Task<ResidencePermitCheck> CheckAsync(ResidencePermitQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var message = new V1.ResidencePermitQuery { PermitNumber = query.PermitNumber, Nationality = query.Nationality, DateOfBirth = BusinessText.Of(query.DateOfBirth), Surname = query.Surname };
        var result = await calls.CallAsync(AdapterIds.ResidencePermits, options => client.CheckAsync(message, options), cancellationToken);
        return new ResidencePermitCheck(result.Result, result.HasValidUntil ? BusinessText.Date(result.ValidUntil) : null, result.Reference);
    }
}

/// <summary>Client side of the Business contract's text conventions (business.proto).</summary>
internal static class BusinessText
{
    public static string Of(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Of(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Of(DateTimeOffset value) => value.ToString("O", CultureInfo.InvariantCulture);

    public static decimal Decimal(string value) => decimal.Parse(value, NumberStyles.Number, CultureInfo.InvariantCulture);

    public static DateOnly Date(string value) => DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static CheckResult Check(V1.CheckResult m) => new(m.Check, Enum.Parse<CheckStatus>(m.Status), m.Result, m.HasReference ? m.Reference : null);

    /// <summary>A failure the in-process screening and SLTD adapters turned into an Unavailable result.</summary>
    public static bool IsUnavailable(Exception e, CancellationToken cancellationToken) =>
        e is HttpRequestException or TaskCanceledException or JsonException or ProviderUnavailableException && !cancellationToken.IsCancellationRequested;
}
