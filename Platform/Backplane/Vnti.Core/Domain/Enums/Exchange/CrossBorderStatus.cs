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

    /// <summary>O38: the provider asked the requester to clarify; the response target is paused until the answer arrives.</summary>
    ClarificationRequested,

    /// <summary>O38: the requester withdrew the request before it was answered.</summary>
    Withdrawn,
}
