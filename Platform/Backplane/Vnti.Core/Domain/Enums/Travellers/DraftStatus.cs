using Vnti.Core.Domain.Entities;
namespace Vnti.Core.Domain.Enums;

/// <summary>Home-side state of one destination application, as the traveller sees it.</summary>
public enum DraftStatus
{
    Draft,
    Submitting,
    Submitted,
    PaymentRequired,
    InAssessment,
    InformationRequested,
    Granted,
    Refused,
    UnderReconsideration,
    Withdrawn,
    RequiresRelink,
    Revoked,
    NotAccepted,
    Expired,

    /// <summary>ADR-049: held at the home service until the first approving country grants.</summary>
    WaitingForApproval,

    /// <summary>ADR-049: never sent, because the first approving country refused or did not accept.</summary>
    NotForwarded,

    /// <summary>OP item 20: the destination suspended the authorisation; it may be reinstated, unlike Revoked.</summary>
    Suspended,

    /// <summary>ADR-092: the traveller answered the country's question; it stays until the country decides or asks again.</summary>
    Resubmitted,
}
