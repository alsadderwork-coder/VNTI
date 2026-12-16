namespace Vnti.Core.Domain.Enums;

public enum LedgerEntryKind
{
    Collected,
    Refunded,
    ChargedBack,

    /// <summary>A fee line waived by an exemption: the amount not charged, for reporting only.</summary>
    Exempted,
}
