namespace Vnti.Core.Domain.Enums;

public enum LedgerEntryKind
{
    Collected,

    /// <summary>Written before fees became non-refundable (ADR-084). Kept so that the append-only ledger stays readable; nothing writes it.</summary>
    Refunded,

    ChargedBack,

    /// <summary>A fee line waived by an exemption: the amount not charged, for reporting only.</summary>
    Exempted,

    /// <summary>ADR-049 decision 4: the fee of this application, collected by the first approving member country (recipient is this government).</summary>
    CollectedByMember,
}
