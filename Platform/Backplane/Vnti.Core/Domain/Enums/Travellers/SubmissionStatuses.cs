namespace Vnti.Core.Domain.Enums;

/// <summary>ADR-049: the submission as the home service and officers follow it.</summary>
public enum SubmissionInternalStatus
{
    AwaitingPayment,
    AwaitingFirstApproval,
    FirstApprovalRefused,
    AwaitingDestinations,
    Completed,
    Withdrawn,
}

/// <summary>ADR-049: the submission as the traveller sees it.</summary>
public enum SubmissionExternalStatus
{
    PaymentRequired,
    InProgress,
    ActionRequired,
    Completed,
    NotApproved,
    Withdrawn,
}

/// <summary>ADR-074 (Ahmad 22 Dec 08:36Z): the application's main status, shown with its sub status.</summary>
public enum SubmissionMainStatus
{
    InProgress,
    Completed,
}

/// <summary>
/// ADR-074 (Ahmad 22 Dec 08:36Z): what the application is waiting on, or how it ended. Partially approved means at least
/// one country approved and at least one did not (or has not yet).
/// </summary>
public enum SubmissionSubStatus
{
    /// <summary>ADR-083: sent but not paid. No country works on it; the traveller can still change or discard it.</summary>
    Draft,

    /// <summary>A country added to, or renewed in, a paid application waits for its fee.</summary>
    AwaitingPayment,
    FirstApprovalReview,
    UnderReview,
    ActionNeeded,
    PartiallyApproved,
    Approved,
    Refused,
    Withdrawn,
    Expired,
}

/// <summary>ADR-049: who approves first.</summary>
public enum FirstApprovalKind
{
    /// <summary>The traveller's own member country, through its home approval product.</summary>
    Home,

    /// <summary>The chosen destination the traveller named, for a citizen of a country that is not a member.</summary>
    Primary,
}

/// <summary>ADR-049: the part a draft plays in its submission.</summary>
public enum DraftRole
{
    Destination,

    /// <summary>The home approval application in the traveller's own country (not a destination).</summary>
    HomeApproval,

    /// <summary>A destination application that is also the first approval.</summary>
    Primary,
}
