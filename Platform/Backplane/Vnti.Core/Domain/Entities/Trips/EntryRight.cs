namespace Vnti.Core.Domain.Entities;

/// <summary>
/// ADR-074: an entry right a destination sold under one of its pre-clearances, kept by that destination's node. The
/// visa itself is issued by the destination's own eVisa system; this row holds its reference, the entries used at the
/// border and the payment that bought it. Status values are <see cref="Services.Messaging.EntryRightStatuses"/>.
/// </summary>
public class EntryRight
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual Guid HomeDraftId { get; protected set; }
    public virtual string HomeDeployment { get; protected set; } = string.Empty;

    /// <summary>The number the eVisa system receives, for example JM-EV-01A2B3C4.</summary>
    public virtual string Number { get; protected set; } = string.Empty;
    public virtual string TypeCode { get; protected set; } = string.Empty;
    public virtual string Nationality { get; protected set; } = string.Empty;
    public virtual decimal Amount { get; protected set; }
    public virtual string Currency { get; protected set; } = string.Empty;
    public virtual string Status { get; set; } = string.Empty;
    public virtual Guid? OrderId { get; set; }
    public virtual string? CheckoutUrl { get; set; }
    public virtual string? EvisaReference { get; set; }
    public virtual int? EntriesAllowed { get; protected set; }
    public virtual int EntriesUsed { get; set; }
    public virtual int StayDays { get; protected set; }
    public virtual DateTimeOffset? IssuedAt { get; set; }
    public virtual DateTimeOffset? ValidUntil { get; set; }

    /// <summary>Calls to the eVisa system: attempts, next try and the last error (retried with backoff).</summary>
    public virtual int Attempts { get; set; }
    public virtual DateTimeOffset? NextAttemptAt { get; set; }
    public virtual string? LastError { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected EntryRight()
    {
    }

    public static EntryRight Create(Guid id, Guid applicationId, Guid homeDraftId, string homeDeployment, string number, string typeCode, string nationality,
        decimal amount, string currency, int? entriesAllowed, int stayDays, string status, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        HomeDraftId = homeDraftId,
        HomeDeployment = homeDeployment,
        Number = number,
        TypeCode = typeCode,
        Nationality = nationality,
        Amount = amount,
        Currency = currency,
        EntriesAllowed = entriesAllowed,
        StayDays = stayDays,
        Status = status,
        CreatedAt = now,
        UpdatedAt = now,
    };
}

/// <summary>ADR-074: the home service's copy of an entry right, as the destination last reported it.</summary>
public class TravellerEntryRight
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual Guid DraftId { get; protected set; }
    public virtual string Destination { get; protected set; } = string.Empty;
    public virtual string TypeCode { get; protected set; } = string.Empty;
    public virtual string Status { get; set; } = string.Empty;
    public virtual string? Number { get; set; }
    public virtual string? QuoteJson { get; set; }
    public virtual string? CheckoutUrl { get; set; }
    public virtual string? EvisaReference { get; set; }
    public virtual int? EntriesAllowed { get; set; }
    public virtual int EntriesUsed { get; set; }
    public virtual int StayDays { get; set; }
    public virtual DateTimeOffset? ValidUntil { get; set; }
    public virtual string? Reason { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected TravellerEntryRight()
    {
    }

    public static TravellerEntryRight Create(Guid id, Guid travellerId, Guid draftId, string destination, string typeCode, string status, DateTimeOffset now) => new()
    {
        Id = id,
        TravellerId = travellerId,
        DraftId = draftId,
        Destination = destination,
        TypeCode = typeCode,
        Status = status,
        CreatedAt = now,
        UpdatedAt = now,
    };
}
