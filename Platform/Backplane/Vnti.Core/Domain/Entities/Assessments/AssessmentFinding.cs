using Vnti.Core.Domain.Enums;
namespace Vnti.Core.Domain.Entities;

/// <summary>
/// One rule's finding for one application, with its explanation and the evidence it used. Evidence
/// confidence stays on the evidence; the finding states what the rule concluded.
/// </summary>
public class AssessmentFinding
{
    public virtual Guid Id { get; protected set; }
    public virtual Guid ApplicationId { get; protected set; }
    public virtual int Round { get; protected set; }
    public virtual AssessmentDimension Dimension { get; protected set; }
    public virtual string RuleId { get; protected set; } = string.Empty;
    public virtual FindingOutcome Outcome { get; protected set; }
    public virtual string Explanation { get; protected set; } = string.Empty;
    public virtual string? EvidenceRef { get; protected set; }
    public virtual int ProductVersionNumber { get; protected set; }
    public virtual DateTimeOffset CreatedAt { get; protected set; }

    protected AssessmentFinding()
    {
    }

    public static AssessmentFinding Create(Guid id, Guid applicationId, int round, AssessmentDimension dimension, string ruleId, FindingOutcome outcome, string explanation, string? evidenceRef, int productVersionNumber, DateTimeOffset now) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        Round = round,
        Dimension = dimension,
        RuleId = ruleId,
        Outcome = outcome,
        Explanation = explanation,
        EvidenceRef = evidenceRef,
        ProductVersionNumber = productVersionNumber,
        CreatedAt = now,
    };
}
