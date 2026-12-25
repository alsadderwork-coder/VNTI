namespace Vnti.Core.Domain.Enums;

/// <summary>An officer's check of a passport without a chip (ADR-079).</summary>
public enum DocumentReviewStatus
{
    Open,
    Accepted,

    /// <summary>The picture cannot be used: the traveller adds a new one and repeats the identity check.</summary>
    PictureRequested,

    /// <summary>This passport is not accepted: it leaves the profile and the traveller adds another.</summary>
    Refused,

    /// <summary>A newer identity check opened another review.</summary>
    Superseded,
}
