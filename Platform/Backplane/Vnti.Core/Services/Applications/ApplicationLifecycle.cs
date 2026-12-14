using Vnti.Core.Domain.Applications;
using Vnti.Core.Domain.Travellers;

namespace Vnti.Core.Services.Applications;

/// <summary>Allowed status transitions of a destination application (SRS 7.3) and their traveller-visible form.</summary>
public static class ApplicationLifecycle
{
    private static readonly Dictionary<ApplicationStatus, ApplicationStatus[]> Allowed = new()
    {
        [ApplicationStatus.Received] = [ApplicationStatus.AwaitingPayment, ApplicationStatus.InAssessment, ApplicationStatus.Withdrawn],
        [ApplicationStatus.AwaitingPayment] = [ApplicationStatus.InAssessment, ApplicationStatus.Withdrawn],
        [ApplicationStatus.InAssessment] = [ApplicationStatus.UnderReview, ApplicationStatus.Granted, ApplicationStatus.Withdrawn],
        [ApplicationStatus.UnderReview] = [ApplicationStatus.Granted, ApplicationStatus.Refused, ApplicationStatus.InformationRequested, ApplicationStatus.Withdrawn],
        [ApplicationStatus.InformationRequested] = [ApplicationStatus.UnderReview, ApplicationStatus.Refused, ApplicationStatus.Withdrawn],
        [ApplicationStatus.Granted] = [],
        [ApplicationStatus.Refused] = [],
        [ApplicationStatus.Withdrawn] = [],
    };

    public static bool CanMove(ApplicationStatus from, ApplicationStatus to) => Allowed[from].Contains(to);

    public static bool IsFinal(ApplicationStatus status) => Allowed[status].Length == 0;

    /// <summary>What the traveller sees. Internal steps (assessment, review) collapse into one status.</summary>
    public static DraftStatus ToTravellerStatus(ApplicationStatus status) => status switch
    {
        ApplicationStatus.Received => DraftStatus.Submitted,
        ApplicationStatus.AwaitingPayment => DraftStatus.PaymentRequired,
        ApplicationStatus.InAssessment or ApplicationStatus.UnderReview => DraftStatus.InAssessment,
        ApplicationStatus.InformationRequested => DraftStatus.InformationRequested,
        ApplicationStatus.Granted => DraftStatus.Granted,
        ApplicationStatus.Refused => DraftStatus.Refused,
        ApplicationStatus.Withdrawn => DraftStatus.Withdrawn,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}
