using Vnti.Core.Services.Messaging;
using System.Globalization;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Assessments;
using Vnti.Core.Services.Financial;
using Vnti.Core.Services.Providers;
using V1 = Vnti.Contracts.Business.V1;

namespace Vnti.Business.Api.Common.Services;

/// <summary>Server side of the Business contract: requests from messages, answers to messages (conventions in business.proto).</summary>
internal static class BusinessMapping
{
    public static decimal Decimal(string value) => decimal.Parse(value, NumberStyles.Number, CultureInfo.InvariantCulture);

    public static string Text(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    public static DateOnly Date(string value) => DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Text(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateTimeOffset Instant(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    public static string Text(DateTimeOffset value) => value.ToString("O", CultureInfo.InvariantCulture);

    public static ScreeningRequest FromMessage(V1.ScreeningRequest m) => new(m.SubjectRef, m.GivenNames, m.Surname, Date(m.DateOfBirth), m.Nationality);

    public static V1.CheckResult ToMessage(CheckResult r)
    {
        var message = new V1.CheckResult { Check = r.CheckKind, Status = r.Status.ToString(), Result = r.ResultCode };
        if (r.Reference is not null)
        {
            message.Reference = r.Reference;
        }

        return message;
    }

    public static V1.ScreeningOutcome ToMessage(ScreeningOutcome o)
    {
        var message = new V1.ScreeningOutcome { Result = ToMessage(o.Result) };
        foreach (var s in o.Sources)
        {
            var source = new V1.ScreeningSource { Source = s.Source, Kind = s.Kind.ToString(), Available = s.Available };
            if (s.ListVersion is not null)
            {
                source.ListVersion = s.ListVersion;
            }

            message.Sources.Add(source);
        }

        message.Hits.AddRange(o.Hits.Select(h => new V1.ScreeningHit
        {
            Source = h.Source, SourceKind = h.SourceKind.ToString(), ListVersion = h.ListVersion, MatchType = h.MatchType, Confidence = Text(h.Confidence), MatchAttributes = h.MatchAttributes,
        }));
        return message;
    }

    public static BorderAuthorisationRecord FromMessage(V1.BorderAuthorisationRecord m) => new(
        m.AuthorisationNumber, m.Revision, m.Status, m.ProductCode, Instant(m.ValidFrom), Instant(m.ValidUntil), m.MaxStayDays,
        m.DocumentType, m.DocumentIssuingCountry, m.DocumentNumber, m.Nationality, m.FastTrack);

    public static NationalAuthorisationRecord FromMessage(V1.NationalAuthorisationRecord m) => new(
        m.AuthorisationNumber, m.Revision, m.Status, m.ProductCode, Instant(m.ValidFrom), Instant(m.ValidUntil),
        m.DocumentType, m.DocumentIssuingCountry, m.DocumentNumber, m.Nationality);

    public static IdentitySessionRequest FromMessage(V1.IdentitySessionRequest m) => new(
        m.Reference, m.DocumentType, m.IssuingCountry, m.DocumentNumber, m.GivenNames, m.Surname, Date(m.DateOfBirth), m.Nationality, new Uri(m.ResultUrl));

    public static CheckoutRequest FromMessage(V1.CheckoutRequest m) => new(
        Guid.Parse(m.OrderId), Decimal(m.Amount), m.Currency, m.Description, new Uri(m.ReturnUrl), new Uri(m.WebhookUrl));

    public static V1.PaymentRecord ToMessage(ProviderPaymentRecord r) => new()
    {
        CheckoutId = r.CheckoutId, OrderId = r.OrderId.ToString(), Status = r.Status, Amount = Text(r.Amount), Currency = r.Currency, Refunded = Text(r.Refunded), ChargedBack = r.ChargedBack,
    };

    public static IdentityVerificationRequest FromMessage(V1.IdentityVerificationRequest m) => new(
        m.TravellerRef, m.DocumentType, m.IssuingCountry, m.DocumentNumber, m.GivenNames, m.Surname, Date(m.DateOfBirth), m.FaceToken,
        m.AdditionalCaptures.Count > 0 ? m.AdditionalCaptures.Select(c => new BiometricCapture(c.Modality, c.Token)).ToList() : null,
        m.PreviousDocument is { } previous ? new PreviousDocument(previous.DocumentType, previous.IssuingCountry, previous.DocumentNumber) : null,
        m.HasReferencePortrait ? m.ReferencePortrait.ToByteArray() : null,
        m.PrintedPortrait);

    public static V1.IdentityVerificationResult ToMessage(IdentityVerificationResult r)
    {
        var message = new V1.IdentityVerificationResult { Provider = r.Provider, ChipStatus = r.ChipStatus };
        foreach (var e in r.Evidence)
        {
            var evidence = new V1.ProviderEvidence { Kind = e.Kind, Outcome = e.Outcome, Reference = e.Reference };
            if (e.Confidence is { } confidence)
            {
                evidence.Confidence = Text(confidence);
            }

            if (e.Modality is not null)
            {
                evidence.Modality = e.Modality;
            }

            if (e.Method is not null)
            {
                evidence.Method = e.Method;
            }

            if (e.ReasonCode is not null)
            {
                evidence.ReasonCode = e.ReasonCode;
            }

            if (e.Quality is { } quality)
            {
                evidence.Quality = Text(quality);
            }

            message.Evidence.Add(evidence);
        }

        if (r.Chip is { } chip)
        {
            var chipMessage = new V1.ChipReadData { Sod = chip.Sod };
            foreach (var (group, value) in chip.DataGroups)
            {
                chipMessage.DataGroups.Add(group, value);
            }

            message.Chip = chipMessage;
        }

        if (r.Photos?.Passport is { } passport)
        {
            message.PassportPhoto = Google.Protobuf.ByteString.CopyFrom(passport);
        }

        if (r.Photos?.Live is { } live)
        {
            message.LivePhoto = Google.Protobuf.ByteString.CopyFrom(live);
        }

        return message;
    }

    public static V1.FinancialExtraction ToMessage(FinancialExtraction x)
    {
        var message = new V1.FinancialExtraction
        {
            DocumentClass = x.DocumentClass, ClassConfidence = Text(x.ClassConfidence), Method = x.Method, Provider = x.Provider, SourceVerified = x.SourceVerified,
        };
        foreach (var f in x.Fields)
        {
            var field = new V1.ExtractedField { Name = f.Name, Value = f.Value, Confidence = Text(f.Confidence), Source = f.Source };
            if (f.Page is { } page)
            {
                field.Page = page;
            }

            message.Fields.Add(field);
        }

        foreach (var t in x.Transactions)
        {
            var transaction = new V1.ExtractedTransaction { Date = Text(t.Date), Description = t.Description, Amount = Text(t.Amount), Currency = t.Currency, Confidence = Text(t.Confidence) };
            if (t.RunningBalance is { } balance)
            {
                transaction.RunningBalance = Text(balance);
            }

            if (t.Page is { } page)
            {
                transaction.Page = page;
            }

            message.Transactions.Add(transaction);
        }

        message.PagesPresent.AddRange(x.PagesPresent);
        if (x.PageCount is { } count)
        {
            message.PageCount = count;
        }

        message.AuthenticityIndicators.AddRange(x.AuthenticityIndicators);
        return message;
    }

    public static CardPrintRequest FromMessage(V1.CardPrintRequest m) => new(
        m.CardNumber, m.CardVersion, m.HomeCountry, m.GivenNames, m.Surname, Date(m.DateOfBirth), m.Nationality, m.DocumentNumber,
        m.HasDocumentExpiresOn ? Date(m.DocumentExpiresOn) : null, Instant(m.ValidUntil),
        m.Destinations.Select(d => new CardPrintDestination(d.Country, Instant(d.ValidUntil))).ToList(),
        m.Delivery is { } to ? new ContactDetailsV1(to.AddressLine1, to.HasAddressLine2 ? to.AddressLine2 : null, to.City, to.HasRegion ? to.Region : null, to.HasPostalCode ? to.PostalCode : null, to.Country, to.Phone) : null);
}
