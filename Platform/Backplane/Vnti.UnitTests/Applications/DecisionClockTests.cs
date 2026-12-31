using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;
using Vnti.Core.Services.Applications;

namespace Vnti.UnitTests.Applications;

/// <summary>ADR-098: the time to decide stands still while the traveller has to answer.</summary>
public sealed class DecisionClockTests
{
    private static readonly DateTimeOffset Start = new(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_staff_are_warned_when_the_last_quarter_begins()
    {
        var application = Started(72);
        Assert.Equal(Start.AddHours(72), application.DecisionDueAt);
        Assert.Equal(Start.AddHours(54), application.DecisionWarnAt);
    }

    [Fact]
    public void The_time_of_an_information_request_does_not_count()
    {
        var application = Started(72);
        DecisionClock.StatusChanged(application, ApplicationStatus.UnderReview, ApplicationStatus.InformationRequested, Start.AddHours(10));
        Assert.Equal(Start.AddHours(10), application.DecisionPausedAt);
        DecisionClock.StatusChanged(application, ApplicationStatus.InformationRequested, ApplicationStatus.InAssessment, Start.AddHours(34));
        Assert.Null(application.DecisionPausedAt);
        Assert.Equal(Start.AddHours(96), application.DecisionDueAt);
        Assert.Equal(Start.AddHours(78), application.DecisionWarnAt);
    }

    [Fact]
    public void A_late_case_that_gets_time_back_is_told_again_when_it_is_late_again()
    {
        var application = Started(8);
        application.DecisionWarnedAt = application.DecisionLateToldAt = Start.AddHours(9);
        DecisionClock.StatusChanged(application, ApplicationStatus.UnderReview, ApplicationStatus.InformationRequested, Start.AddHours(7));
        DecisionClock.StatusChanged(application, ApplicationStatus.InformationRequested, ApplicationStatus.UnderReview, Start.AddHours(12));
        Assert.Null(application.DecisionLateToldAt);
        Assert.NotNull(application.DecisionWarnedAt); // one hour is left: still in the last quarter
    }

    [Fact]
    public void A_case_without_a_time_to_decide_has_no_clock()
    {
        var application = Application();
        DecisionClock.StatusChanged(application, ApplicationStatus.UnderReview, ApplicationStatus.InformationRequested, Start);
        Assert.Null(application.DecisionPausedAt);
    }

    private static DestinationApplication Started(int hours)
    {
        var application = Application();
        DecisionClock.Start(application, Start, hours);
        return application;
    }

    private static DestinationApplication Application() =>
        DestinationApplication.Create(Guid.NewGuid(), "JM", "JM-2027-1", "subject", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "JM-PRECLEARANCE", 1, false, "", "", "", "JOR", Start);
}
