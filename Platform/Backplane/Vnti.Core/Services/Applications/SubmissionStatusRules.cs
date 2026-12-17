using Vnti.Core.Domain.Enums;

namespace Vnti.Core.Services.Applications;

/// <summary>One application of a submission as the status rules see it.</summary>
public sealed record SubmissionPart(DraftRole Role, DraftStatus Status, bool Gate, bool WaitsOnTraveller = false);

/// <summary>
/// ADR-049 decision 7: the internal status (home service and officers) and the external status (the traveller) of a
/// submission, derived from its applications. One function, so both are always computed the same way.
/// </summary>
public static class SubmissionStatusRules
{
    /// <summary>Statuses after which nothing changes without a new application.</summary>
    public static bool IsFinal(DraftStatus status) =>
        status is DraftStatus.Granted or DraftStatus.Refused or DraftStatus.NotAccepted or DraftStatus.Withdrawn or DraftStatus.NotForwarded or DraftStatus.Revoked or DraftStatus.Expired;

    /// <summary>The first approval did not approve: the waiting applications are not sent.</summary>
    public static bool StopsForwarding(DraftStatus status) => status is DraftStatus.Refused or DraftStatus.NotAccepted or DraftStatus.Withdrawn;

    public static (SubmissionInternalStatus Internal, SubmissionExternalStatus External) Compute(IReadOnlyList<SubmissionPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Count == 0 || (parts.All(p => p.Status is DraftStatus.Withdrawn or DraftStatus.NotForwarded) && parts.Any(p => p.Status == DraftStatus.Withdrawn)))
        {
            return (SubmissionInternalStatus.Withdrawn, SubmissionExternalStatus.Withdrawn);
        }

        var gate = parts.FirstOrDefault(p => p.Gate);
        var destinations = parts.Where(p => p.Role != DraftRole.HomeApproval).ToList();
        var paymentDue = parts.Any(p => p.Status == DraftStatus.PaymentRequired);
        var actionDue = parts.Any(p => p.WaitsOnTraveller || p.Status is DraftStatus.InformationRequested or DraftStatus.RequiresRelink);

        SubmissionInternalStatus internalStatus;
        if (gate is not null && gate.Status != DraftStatus.Granted && !(gate.Role == DraftRole.Primary && gate.Status is DraftStatus.Revoked or DraftStatus.Expired))
        {
            internalStatus = gate.Status == DraftStatus.PaymentRequired ? SubmissionInternalStatus.AwaitingPayment
                : StopsForwarding(gate.Status) ? SubmissionInternalStatus.FirstApprovalRefused
                : SubmissionInternalStatus.AwaitingFirstApproval;
        }
        else
        {
            internalStatus = destinations.All(p => IsFinal(p.Status)) ? SubmissionInternalStatus.Completed : SubmissionInternalStatus.AwaitingDestinations;
        }

        var externalStatus = internalStatus switch
        {
            SubmissionInternalStatus.FirstApprovalRefused => SubmissionExternalStatus.NotApproved,
            SubmissionInternalStatus.Completed => destinations.Any(p => p.Status is DraftStatus.Granted or DraftStatus.Revoked or DraftStatus.Expired)
                ? SubmissionExternalStatus.Completed
                : SubmissionExternalStatus.NotApproved,
            _ when paymentDue => SubmissionExternalStatus.PaymentRequired,
            _ when actionDue => SubmissionExternalStatus.ActionRequired,
            _ => SubmissionExternalStatus.InProgress,
        };

        return (internalStatus, externalStatus);
    }
}
