using Vnti.Core.Domain.Entities;
using Vnti.Core.Domain.Enums;

namespace Vnti.Core.Services.Applications;

/// <summary>
/// ADR-098: the time a country has to decide. It starts with the assessment (or the payment), stands still while the
/// traveller has to answer an information request, and never decides anything: a late case only shows it and tells the staff.
/// </summary>
public static class DecisionClock
{
    public static void Start(DestinationApplication application, DateTimeOffset from, int hours)
    {
        ArgumentNullException.ThrowIfNull(application);
        application.DecisionDueAt = from.AddHours(hours);
        application.DecisionWarnAt = application.DecisionDueAt.Value.AddHours(-hours / 4d);
        application.DecisionPausedAt = null;
        application.DecisionWarnedAt = null;
        application.DecisionLateToldAt = null;
    }

    /// <summary>Stops the clock when the traveller has to answer and moves it on by the time that passed when they did.</summary>
    public static void StatusChanged(DestinationApplication application, ApplicationStatus from, ApplicationStatus to, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(application);
        if (application.DecisionDueAt is null || from == to)
        {
            return;
        }

        if (to == ApplicationStatus.InformationRequested)
        {
            application.DecisionPausedAt ??= now;
        }
        else if (application.DecisionPausedAt is { } since)
        {
            var waited = now - since;
            application.DecisionDueAt += waited;
            application.DecisionWarnAt += waited;
            application.DecisionPausedAt = null;
            if (application.DecisionWarnAt > now)
            {
                application.DecisionWarnedAt = null;
            }

            if (application.DecisionDueAt > now)
            {
                application.DecisionLateToldAt = null;
            }
        }
    }
}
