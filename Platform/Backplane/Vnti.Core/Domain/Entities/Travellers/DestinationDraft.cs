using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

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

    /// <summary>ADR-063 (walkthrough item 13): the destination's decision reason code; this country's staff see only this and the outcome.</summary>
    public virtual string? DecisionReasonCode { get; set; }

    /// <summary>ADR-063: the reason's label in the destination's languages (JSON), for the traveller.</summary>
    public virtual string? DecisionReasonLabelJson { get; set; }

    /// <summary>ADR-063: the officer's note to the traveller, encrypted; shown only to the traveller.</summary>
    public virtual string? DecisionNoteProtected { get; set; }

    /// <summary>ADR-063 (walkthrough item 12): document types the destination asks for that this hosting country withholds from it (comma separated).</summary>
    public virtual string? WithheldAttachments { get; set; }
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

    /// <summary>ADR-049: the part this draft plays in its submission.</summary>
    public virtual DraftRole Role { get; set; }

    /// <summary>ADR-049 decision 8: the destination's workflow asked for a card; acted on when the submission completes.</summary>
    public virtual bool CardRequested { get; set; }

    /// <summary>ADR-049 decision 4: the fee was collected by the first approver; its reference, amount and currency (JSON).</summary>
    public virtual string? PrepaidJson { get; set; }

    /// <summary>When the traveller was reminded that the authorisation expires soon; set once.</summary>
    public virtual DateTimeOffset? ExpiryReminderSentAt { get; set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }
    public virtual DateTimeOffset UpdatedAt { get; set; }

    /// <summary>ADR-092: the question the traveller answered last; a second answer to it is refused.</summary>
    public virtual Guid? AnsweredRequestId { get; set; }

    /// <summary>ADR-092: that question and what the traveller sent, encrypted; shown only to the traveller.</summary>
    public virtual string? InformationAnswerProtected { get; set; }

    /// <summary>ADR-095: on the home approval only: this country's risk level and the officer's note for the other countries, encrypted; never shown to the traveller.</summary>
    public virtual string? HomeAssessmentProtected { get; set; }

    /// <summary>ADR-094: the last day of a suspension that has an end, and when the approval became valid again.</summary>
    public virtual DateOnly? SuspendedUntil { get; set; }
    public virtual DateTimeOffset? ReinstatedAt { get; set; }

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
