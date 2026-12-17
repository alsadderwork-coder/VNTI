namespace Vnti.Core.Domain.Enums;

public enum LedgerEntryKind
{
    Collected,
    Refunded,
    ChargedBack,

    /// <summary>A fee line waived by an exemption: the amount not charged, for reporting only.</summary>
    Exempted,

    /// <summary>ADR-049 decision 4: the fee of this application, collected by the first approving member country (recipient is this government).</summary>
    CollectedByMember,
}
