namespace Vnti.Core.Domain.Entities;

/// <summary>
/// ADR-073: one payment the operator collects for a country in operator mode. The id is the node's payment order id, so
/// the node, the operator and the payment provider name the same payment. No traveller data: country, application
/// number, amounts, the node's fee lines and provider references only.
/// </summary>
public class OperatorPayment
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;
    public virtual string? ApplicationNumber { get; protected set; }
    public virtual string Description { get; protected set; } = string.Empty;
    public virtual decimal Amount { get; protected set; }
    public virtual string Currency { get; protected set; } = string.Empty;

    /// <summary>The node's fee lines as JSON (code, label, recipient, account code, amount, tax rate).</summary>
    public virtual string LinesJson { get; protected set; } = "[]";

    /// <summary>open, paid, failed, refunded, partially-refunded, disputed or charged-back.</summary>
    public virtual string Status { get; set; } = OperatorPaymentStatuses.Open;
    public virtual decimal Refunded { get; set; }
    public virtual string CheckoutId { get; protected set; } = string.Empty;
    public virtual string CheckoutUrl { get; protected set; } = string.Empty;

    /// <summary>Where the operator forwards the provider's events: the node's own payment webhook.</summary>
    public virtual string NodeWebhookUrl { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset? PaidAt { get; set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected OperatorPayment()
    {
    }

    public static OperatorPayment Create(Guid orderId, string countryCode, string? applicationNumber, string description, decimal amount, string currency, string linesJson, string checkoutId, string checkoutUrl, string nodeWebhookUrl, DateTimeOffset now) => new()
    {
        Id = orderId,
        CountryCode = countryCode,
        ApplicationNumber = applicationNumber,
        Description = description,
        Amount = amount,
        Currency = currency,
        LinesJson = linesJson,
        CheckoutId = checkoutId,
        CheckoutUrl = checkoutUrl,
        NodeWebhookUrl = nodeWebhookUrl,
        CreatedAt = now,
        UpdatedAt = now,
    };
}

public static class OperatorPaymentStatuses
{
    public const string Open = "open";
    public const string Paid = "paid";
    public const string Failed = "failed";
    public const string Refunded = "refunded";
    public const string PartiallyRefunded = "partially-refunded";
    public const string Disputed = "disputed";
    public const string ChargedBack = "charged-back";

    /// <summary>Statuses in which the money was captured at some point.</summary>
    public static readonly string[] Captured = [Paid, Refunded, PartiallyRefunded, Disputed, ChargedBack];
}

/// <summary>ADR-073: a provider event the operator has already applied and forwarded (idempotency).</summary>
public class OperatorPaymentEvent
{
    public virtual string Id { get; protected set; } = string.Empty;
    public virtual Guid PaymentId { get; protected set; }
    public virtual string Type { get; protected set; } = string.Empty;
    public virtual string Body { get; protected set; } = string.Empty;
    public virtual DateTimeOffset ReceivedAt { get; protected set; }

    /// <summary>HTTP status the node answered when the event was forwarded; 0 when it could not be reached.</summary>
    public virtual int ForwardStatus { get; set; }
    public virtual DateTimeOffset? ForwardedAt { get; set; }

    protected OperatorPaymentEvent()
    {
    }

    public static OperatorPaymentEvent Create(string id, Guid paymentId, string type, string body, DateTimeOffset now) => new()
    {
        Id = id,
        PaymentId = paymentId,
        Type = type,
        Body = body,
        ReceivedAt = now,
    };
}

/// <summary>
/// ADR-073: the operator's ledger, one row per fee line per money movement (collected, refunded, charged back). Amounts
/// are signed (money returned is negative). A row belongs to at most one settlement statement.
/// </summary>
public class OperatorLedgerEntry
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid PaymentId { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;
    public virtual string Kind { get; protected set; } = string.Empty;
    public virtual string LineCode { get; protected set; } = string.Empty;

    /// <summary>government or platform (the operator's own fee).</summary>
    public virtual string Recipient { get; protected set; } = string.Empty;
    public virtual string? AccountCode { get; protected set; }
    public virtual decimal Amount { get; protected set; }
    public virtual decimal TaxAmount { get; protected set; }
    public virtual string Currency { get; protected set; } = string.Empty;
    public virtual string Reference { get; protected set; } = string.Empty;
    public virtual DateTimeOffset OccurredAt { get; protected set; }
    public virtual Guid? StatementId { get; set; }

    protected OperatorLedgerEntry()
    {
    }

    public static OperatorLedgerEntry Create(Guid id, Guid paymentId, string countryCode, string kind, string lineCode, string recipient, string? accountCode, decimal amount, decimal taxAmount, string currency, string reference, DateTimeOffset now) => new()
    {
        Id = id,
        PaymentId = paymentId,
        CountryCode = countryCode,
        Kind = kind,
        LineCode = lineCode,
        Recipient = recipient,
        AccountCode = accountCode,
        Amount = amount,
        TaxAmount = taxAmount,
        Currency = currency,
        Reference = reference,
        OccurredAt = now,
    };
}

public static class OperatorLedgerKinds
{
    public const string Collected = "collected";
    public const string Refunded = "refunded";
    public const string ChargedBack = "charged-back";
}

/// <summary>
/// ADR-073: what the operator owes one country for one period and currency: the government lines of the ledger rows not
/// yet in a statement, net of refunds and chargebacks. Settled once the transfer is recorded.
/// </summary>
public class OperatorStatement
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual string CountryCode { get; protected set; } = string.Empty;
    public virtual string Currency { get; protected set; } = string.Empty;
    public virtual DateTimeOffset PeriodFrom { get; protected set; }
    public virtual DateTimeOffset PeriodTo { get; protected set; }
    public virtual decimal GovernmentNet { get; protected set; }
    public virtual decimal PlatformNet { get; protected set; }
    public virtual decimal TaxIncluded { get; protected set; }
    public virtual int Entries { get; protected set; }

    /// <summary>The statement body (lines by code, recipient and account) as JSON; the digest is over this text.</summary>
    public virtual string BodyJson { get; protected set; } = "{}";
    public virtual string Digest { get; protected set; } = string.Empty;

    /// <summary>prepared or settled.</summary>
    public virtual string Status { get; set; } = OperatorStatementStatuses.Prepared;
    public virtual string PreparedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset PreparedAt { get; protected set; }
    public virtual string? TransferReference { get; set; }
    public virtual DateOnly? TransferredOn { get; set; }
    public virtual decimal? TransferAmount { get; set; }
    public virtual string? RecordedBy { get; set; }
    public virtual DateTimeOffset? RecordedAt { get; set; }

    protected OperatorStatement()
    {
    }

    public static OperatorStatement Create(Guid id, string countryCode, string currency, DateTimeOffset from, DateTimeOffset to, decimal governmentNet, decimal platformNet, decimal tax, int entries, string bodyJson, string digest, string preparedBy, DateTimeOffset now) => new()
    {
        Id = id,
        CountryCode = countryCode,
        Currency = currency,
        PeriodFrom = from,
        PeriodTo = to,
        GovernmentNet = governmentNet,
        PlatformNet = platformNet,
        TaxIncluded = tax,
        Entries = entries,
        BodyJson = bodyJson,
        Digest = digest,
        PreparedBy = preparedBy,
        PreparedAt = now,
    };
}

public static class OperatorStatementStatuses
{
    public const string Prepared = "prepared";
    public const string Settled = "settled";
}

/// <summary>
/// ADR-073: one version of the shared traveller home page content the operator edits (hero, how it works, questions,
/// notices, potential countries). Draft until published; publishing supersedes the previous published version.
/// </summary>
public class SharedContentVersion
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual int VersionNumber { get; protected set; }

    /// <summary>draft, published or superseded.</summary>
    public virtual string Status { get; set; } = SharedContentStatuses.Draft;
    public virtual string BodyJson { get; set; } = "{}";
    public virtual string? ChangeNote { get; set; }
    public virtual string CreatedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual string? UpdatedBy { get; set; }
    public virtual DateTimeOffset? UpdatedAt { get; set; }
    public virtual string? PublishedBy { get; set; }
    public virtual DateTimeOffset? PublishedAt { get; set; }

    /// <summary>The signed bundle (compact JWS) served to home services, set when published.</summary>
    public virtual string? SignedBundle { get; set; }

    protected SharedContentVersion()
    {
    }

    public static SharedContentVersion Create(Guid id, int versionNumber, string bodyJson, string actor, DateTimeOffset now) => new()
    {
        Id = id,
        VersionNumber = versionNumber,
        BodyJson = bodyJson,
        CreatedBy = actor,
        CreatedAt = now,
    };
}

public static class SharedContentStatuses
{
    public const string Draft = "draft";
    public const string Published = "published";
    public const string Superseded = "superseded";
}
