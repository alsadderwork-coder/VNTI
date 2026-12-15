namespace Vnti.Core.Domain.Travellers;

/// <summary>Home-side state of one destination application, as the traveller sees it.</summary>
public enum DraftStatus
{
    Draft,
    Submitting,
    Submitted,
    PaymentRequired,
    InAssessment,
    InformationRequested,
    Granted,
    Refused,
    UnderReconsideration,
    Withdrawn,
    RequiresRelink,
    Revoked,
    NotAccepted,
    Expired,
}

/// <summary>
/// One destination application within a submission (ADR-021). The home keeps the draft and a
/// traveller-visible projection of the node's status; the case itself lives in the node.
/// </summary>
public class DestinationDraft
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid SubmissionId { get; protected set; }
    public virtual Guid TravellerId { get; protected set; }
    public virtual Guid DocumentId { get; set; }
    public virtual string Destination { get; protected set; } = string.Empty;
    public virtual string ProductCode { get; protected set; } = string.Empty;
    public virtual int ProductVersion { get; protected set; }
    public virtual bool Expedited { get; protected set; }
    public virtual string AnswersJson { get; protected set; } = "{}";

    /// <summary>ADR-037: the answers sealed to the destination node's key (a JWE this service cannot open); <see cref="AnswersJson"/> is then empty.</summary>
    public virtual string? SealedAnswers { get; set; }
    public virtual DraftStatus Status { get; set; }
    public virtual string? ApplicationNumber { get; set; }
    public virtual string? NextAction { get; set; }
    public virtual string? QuoteJson { get; set; }
    public virtual string? CheckoutUrl { get; set; }

    /// <summary>ADR-034: the destination's identity verification session the traveller must complete, while it waits.</summary>
    public virtual string? IdentityCheckUrl { get; set; }
    public virtual string? InformationRequest { get; set; }
    public virtual DateTimeOffset? RespondBy { get; set; }
    public virtual string? CredentialJws { get; set; }

    /// <summary>The destination's current OpenID4VCI credential offer (ADR-026); cleared when the authorisation stops being valid.</summary>
    public virtual string? WalletOffer { get; set; }

    /// <summary>The offer's transaction code, protected; e-mailed to the traveller on request, never shown in the portal (ADR-027).</summary>
    public virtual string? WalletTxCodeProtected { get; set; }
    public virtual DateTimeOffset? ValidUntil { get; set; }

    /// <summary>The traveller marked this destination as a priority (ADR-028).</summary>
    public virtual bool Priority { get; set; }

    /// <summary>The earlier application this one renews (ADR-028 one-step renewal).</summary>
    public virtual Guid? RenewsDraftId { get; set; }

    /// <summary>When the traveller was reminded that the authorisation expires soon; set once.</summary>
    public virtual DateTimeOffset? ExpiryReminderSentAt { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

    protected DestinationDraft()
    {
    }

    public static DestinationDraft Create(Guid id, Guid submissionId, Guid travellerId, Guid documentId, string destination, string productCode, int productVersion, bool expedited, string answersJson, DateTimeOffset now) => new()
    {
        Id = id,
        SubmissionId = submissionId,
        TravellerId = travellerId,
        DocumentId = documentId,
        Destination = destination,
        ProductCode = productCode,
        ProductVersion = productVersion,
        Expedited = expedited,
        AnswersJson = answersJson,
        Status = DraftStatus.Draft,
        CreatedAt = now,
        UpdatedAt = now,
    };
}

/// <summary>Published product as mirrored in the home catalogue (read-only copy of a node publication).</summary>
public class CatalogueEntry
{
    public virtual Guid Id { get; protected set; }
    public virtual string Destination { get; protected set; } = string.Empty;
    public virtual string ProductCode { get; protected set; } = string.Empty;
    public virtual int ProductVersion { get; protected set; }
    public virtual string Name { get; protected set; } = string.Empty;
    public virtual string PublicationJson { get; protected set; } = string.Empty;
    public virtual bool Current { get; set; }
    public virtual DateTimeOffset PublishedAt { get; protected set; }

    protected CatalogueEntry()
    {
    }

    public static CatalogueEntry Create(Guid id, string destination, string productCode, int productVersion, string name, string publicationJson, DateTimeOffset publishedAt) => new()
    {
        Id = id,
        Destination = destination,
        ProductCode = productCode,
        ProductVersion = productVersion,
        Name = name,
        PublicationJson = publicationJson,
        Current = true,
        PublishedAt = publishedAt,
    };
}
