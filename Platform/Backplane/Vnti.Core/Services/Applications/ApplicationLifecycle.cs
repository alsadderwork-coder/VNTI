using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;

namespace Vnti.Core.Services.Applications;

/// <summary>Allowed status transitions of a destination application (SRS 7.3) and their traveller-visible form.</summary>
public static class ApplicationLifecycle
{
    private static readonly Dictionary<ApplicationStatus, ApplicationStatus[]> Allowed = new()
    {
        [ApplicationStatus.Received] = [ApplicationStatus.AwaitingPayment, ApplicationStatus.InAssessment, ApplicationStatus.Withdrawn],
        [ApplicationStatus.AwaitingPayment] = [ApplicationStatus.InAssessment, ApplicationStatus.Withdrawn],
        // OP item 28: a Document or Additional information activity asks the traveller during assessment.
        [ApplicationStatus.InAssessment] = [ApplicationStatus.AwaitingPayment, ApplicationStatus.UnderReview, ApplicationStatus.Granted, ApplicationStatus.Withdrawn, ApplicationStatus.InformationRequested],
        // ADR-045: a supervisor may send the run back to an earlier step, so the case is assessed again.
        [ApplicationStatus.UnderReview] = [ApplicationStatus.Granted, ApplicationStatus.Refused, ApplicationStatus.InformationRequested, ApplicationStatus.Withdrawn, ApplicationStatus.InAssessment],
        [ApplicationStatus.InformationRequested] = [ApplicationStatus.UnderReview, ApplicationStatus.Refused, ApplicationStatus.Withdrawn, ApplicationStatus.InAssessment],
        [ApplicationStatus.UnderReconsideration] = [ApplicationStatus.Granted, ApplicationStatus.Refused],
        [ApplicationStatus.Granted] = [],
        [ApplicationStatus.Refused] = [ApplicationStatus.UnderReconsideration],
        // ADR-084: only a discarded application that was paid after all, on the traveller's own service's word.
        [ApplicationStatus.Withdrawn] = [ApplicationStatus.InAssessment],
    };

    public static bool CanMove(ApplicationStatus from, ApplicationStatus to) => Allowed[from].Contains(to);

    /// <summary>Decided or withdrawn. A refusal is final for processing; only a reconsideration request reopens it (FR-APP-014).</summary>
    public static bool IsFinal(ApplicationStatus status) => status is ApplicationStatus.Granted or ApplicationStatus.Refused or ApplicationStatus.Withdrawn;

    /// <summary>What the traveller sees. Internal steps (assessment, review) collapse into one status.</summary>
    public static DraftStatus ToTravellerStatus(ApplicationStatus status) => status switch
    {
        ApplicationStatus.Received => DraftStatus.Submitted,
        ApplicationStatus.AwaitingPayment => DraftStatus.PaymentRequired,
        ApplicationStatus.InAssessment or ApplicationStatus.UnderReview => DraftStatus.InAssessment,
        ApplicationStatus.InformationRequested => DraftStatus.InformationRequested,
        ApplicationStatus.Granted => DraftStatus.Granted,
        ApplicationStatus.Refused => DraftStatus.Refused,
        ApplicationStatus.UnderReconsideration => DraftStatus.UnderReconsideration,
        ApplicationStatus.Withdrawn => DraftStatus.Withdrawn,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}
