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
}
