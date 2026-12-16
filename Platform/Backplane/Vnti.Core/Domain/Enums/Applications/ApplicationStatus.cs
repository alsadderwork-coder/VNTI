namespace Vnti.Core.Domain.Enums;

/// <summary>Case lifecycle in the destination node (SRS 7.3, ADR-021).</summary>
public enum ApplicationStatus
{
    Received,
    AwaitingPayment,
    InAssessment,
    InformationRequested,
    UnderReview,
    UnderReconsideration,
    Granted,
    Refused,
    Withdrawn,
}
