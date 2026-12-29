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
        status is DraftStatus.Granted or DraftStatus.Suspended or DraftStatus.Refused or DraftStatus.NotAccepted or DraftStatus.Withdrawn or DraftStatus.NotForwarded or DraftStatus.Revoked or DraftStatus.Expired;

    /// <summary>The first approval did not approve: the waiting applications are not sent.</summary>
    public static bool StopsForwarding(DraftStatus status) => status is DraftStatus.Refused or DraftStatus.NotAccepted or DraftStatus.Withdrawn;

    /// <summary>A destination line that ended without an authorisation.</summary>
    public static bool EndedNegatively(DraftStatus status) =>
        status is DraftStatus.Refused or DraftStatus.NotAccepted or DraftStatus.NotForwarded or DraftStatus.Withdrawn or DraftStatus.Revoked;

    /// <summary>
    /// ADR-051 decision 2: an application is closed, and a new one may be made, when its first approval refused or did
    /// not accept it, when it was withdrawn, or when every destination line ended without an authorisation.
    /// </summary>
    public static bool IsClosed(SubmissionInternalStatus status, IReadOnlyList<SubmissionPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (status is SubmissionInternalStatus.FirstApprovalRefused or SubmissionInternalStatus.Withdrawn)
        {
            return true;
        }

        var destinations = parts.Where(p => p.Role != DraftRole.HomeApproval).ToList();
        return destinations.Count > 0 && destinations.All(p => EndedNegatively(p.Status));
    }

    /// <summary>
    /// ADR-083 (Ahmad 29 December 2026): an application whose first payment is due is a draft: a fee is asked and no
    /// country has gone on to work on it. It can be changed, discarded or replaced by a new one.
    /// </summary>
    public static bool IsDraft(IReadOnlyList<SubmissionPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return parts.Any(p => p.Status == DraftStatus.PaymentRequired)
            && parts.All(p => p.Status is DraftStatus.PaymentRequired or DraftStatus.WaitingForApproval or DraftStatus.Submitting or DraftStatus.Submitted or DraftStatus.Withdrawn);
    }

    /// <summary>
    /// ADR-051 decision 3: a country may be added to an application unless a line for it is waiting, in progress or
    /// granted. A refused or not accepted line may be asked again once the country's waiting period has passed.
    /// </summary>
    public static bool BlocksAmendment(DraftStatus status) => !EndedNegatively(status) && status != DraftStatus.Expired;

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
        if (gate is not null && gate.Status != DraftStatus.Granted && !(gate.Role == DraftRole.Primary && gate.Status is DraftStatus.Suspended or DraftStatus.Revoked or DraftStatus.Expired))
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
            SubmissionInternalStatus.Completed => destinations.Any(p => p.Status is DraftStatus.Granted or DraftStatus.Suspended or DraftStatus.Revoked or DraftStatus.Expired)
                ? SubmissionExternalStatus.Completed
                : SubmissionExternalStatus.NotApproved,
            _ when paymentDue => SubmissionExternalStatus.PaymentRequired,
            _ when actionDue => SubmissionExternalStatus.ActionRequired,
            _ => SubmissionExternalStatus.InProgress,
        };

        return (internalStatus, externalStatus);
    }

    /// <summary>
    /// ADR-074 (Ahmad 22 Dec 08:36Z): main status and sub status. In progress until every country has decided; then
    /// Completed with Approved (all approved), Partially approved (some approved), Refused (none approved) or Expired
    /// (approvals ran out). While in progress, an action asked of the traveller comes first, then a payment, then
    /// Partially approved once any country approved. A country added by amendment reopens it; a suspended or revoked
    /// country no longer counts as approved.
    /// </summary>
    public static (SubmissionMainStatus Main, SubmissionSubStatus Sub) Progress(IReadOnlyList<SubmissionPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var (internalStatus, _) = Compute(parts);
        var destinations = parts.Where(p => p.Role != DraftRole.HomeApproval).ToList();
        var actionDue = parts.Any(p => p.WaitsOnTraveller || p.Status is DraftStatus.InformationRequested or DraftStatus.RequiresRelink);
        var paymentDue = parts.Any(p => p.Status == DraftStatus.PaymentRequired);
        var approved = destinations.Count(p => p.Status == DraftStatus.Granted);
        switch (internalStatus)
        {
            case SubmissionInternalStatus.Withdrawn:
                return (SubmissionMainStatus.Completed, SubmissionSubStatus.Withdrawn);
            case SubmissionInternalStatus.FirstApprovalRefused:
                return (SubmissionMainStatus.Completed, SubmissionSubStatus.Refused);
            case SubmissionInternalStatus.Completed:
                return (SubmissionMainStatus.Completed,
                    approved > 0 && approved == destinations.Count ? SubmissionSubStatus.Approved
                    : approved > 0 ? SubmissionSubStatus.PartiallyApproved
                    : destinations.Any(p => p.Status == DraftStatus.Expired) ? SubmissionSubStatus.Expired
                    : SubmissionSubStatus.Refused);
        }

        var sub = actionDue ? SubmissionSubStatus.ActionNeeded
            : IsDraft(parts) ? SubmissionSubStatus.Draft
            : paymentDue ? SubmissionSubStatus.AwaitingPayment
            : internalStatus is SubmissionInternalStatus.AwaitingFirstApproval or SubmissionInternalStatus.AwaitingPayment ? SubmissionSubStatus.FirstApprovalReview
            : approved > 0 ? SubmissionSubStatus.PartiallyApproved
            : SubmissionSubStatus.UnderReview;
        return (SubmissionMainStatus.InProgress, sub);
    }
}
