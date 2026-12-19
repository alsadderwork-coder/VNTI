using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>Request for further information to the applicant (FR-APP RFI).</summary>
public class InformationRequest
{
    public virtual Guid Id { get; protected set; }
    public virtual int Version { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual string Question { get; protected set; } = string.Empty;
    public virtual string RequestedBy { get; protected set; } = string.Empty;
    public virtual DateTimeOffset RequestedAt { get; protected set; }
    public virtual DateTimeOffset RespondBy { get; protected set; }
    public virtual InformationRequestStatus Status { get; set; }
    public virtual string? Response { get; set; }
    public virtual DateTimeOffset? RespondedAt { get; set; }

    /// <summary>O37: the documents asked for, as JSON (list of name and required), or null.</summary>
    public virtual string? DocumentsJson { get; set; }

    /// <summary>O37: the form asked for, as JSON (an <c>InformationForm</c> snapshot taken when the question was asked), or null.</summary>
    public virtual string? FormJson { get; set; }

    /// <summary>O37: the traveller's answers to the form, as JSON (field id to answer), or null.</summary>
    public virtual string? AnswersJson { get; set; }

    protected InformationRequest()
    {
    }

    public static InformationRequest Create(Guid id, Guid applicationId, string question, string requestedBy, DateTimeOffset now, DateTimeOffset respondBy) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        Question = question,
        RequestedBy = requestedBy,
        RequestedAt = now,
        RespondBy = respondBy,
        Status = InformationRequestStatus.Open,
    };
}
