using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>A decision with its reason and the rule version used (FR-DEC). Automated decisions can only grant.</summary>
public class Decision
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual DecisionOutcome Outcome { get; protected set; }
    public virtual bool Automated { get; protected set; }
    public virtual string DecidedBy { get; protected set; } = string.Empty;
    public virtual string ReasonCode { get; protected set; } = string.Empty;
    /// <summary>The officer's internal note; it stays at the destination.</summary>
    public virtual string? ReasonText { get; protected set; }

    /// <summary>ADR-063 (walkthrough item 13): optional free text the traveller reads with the reason (relayed by the hosting country, which does not show it to its staff).</summary>
    public virtual string? TravellerNote { get; set; }
    public virtual int ProductVersionNumber { get; protected set; }
    public virtual DecisionStage Stage { get; protected set; }
    public virtual DateTimeOffset DecidedAt { get; protected set; }

    /// <summary>ADR-095: the officer's note for the officers of the countries that wait for this approval; the traveller never sees it.</summary>
    public virtual string? NoteForCountries { get; set; }

    protected Decision()
    {
    }

    public static Decision Create(Guid id, Guid applicationId, DecisionOutcome outcome, bool automated, string decidedBy, string reasonCode, string? reasonText, int productVersionNumber, DateTimeOffset now, DecisionStage stage = DecisionStage.Initial)
    {
        if (automated && outcome == DecisionOutcome.Refuse)
        {
            throw new InvalidOperationException("An automated decision may grant but never refuse (SRS 9.2).");
        }

        return new()
        {
            Id = id,
            ApplicationId = applicationId,
            Outcome = outcome,
            Automated = automated,
            DecidedBy = decidedBy,
            ReasonCode = reasonCode,
            ReasonText = reasonText,
            ProductVersionNumber = productVersionNumber,
            DecidedAt = now,
            Stage = stage,
        };
    }
}
