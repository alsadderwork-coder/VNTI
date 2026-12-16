namespace Vnti.Core.Domain.Enums;

/// <summary>Finding outcome. There is no score and no aggregate (ADR-008).</summary>
public enum FindingOutcome
{
    Satisfied,
    NotSatisfied,
    Unknown,
    ReviewRequired,
}
