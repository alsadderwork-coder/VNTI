namespace Vnti.Core.Domain.Enums;

public enum DiscrepancyKind
{
    /// <summary>A booking expected an arrival that no entry event matches.</summary>
    ExpectedEntryNotObserved,

    /// <summary>An entry has no exit and the permitted stay has passed. Not an overstay (FR-MOV-010).</summary>
    ExitNotRecorded,

    /// <summary>Recorded stays exceed the permitted stay. Not a violation until reviewed (FR-MOV-011).</summary>
    OverstayCandidate,

    /// <summary>An entry beyond the product's entry limit (ADR-040). Not a violation until reviewed.</summary>
    EntryLimitExceeded,
}
