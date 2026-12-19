namespace Vnti.Core.Domain.Enums;

public enum CrossBorderStatus
{
    Pending,
    Released,
    Refused,
    Undeliverable,

    /// <summary>An answer arrived but its attestation did not verify; nothing from it is shown.</summary>
    InvalidResponse,

    /// <summary>OP item 19: the provider holds nothing on the person (signed answer).</summary>
    NoRecord,
}
