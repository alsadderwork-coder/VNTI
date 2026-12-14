# ADR-000: AMAN reuse, extraction and reference boundary

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 1.3 and 9.1.1 require assessing AMAN before building equivalents, and forbid copying AMAN wholesale, modifying AMAN, or coupling VNTI to AMAN at run time. The assessment (docs/aman-reference) found no AMAN component that is both decoupled from Aman.Core and free of a VNTI-blocking gap. Ahmad confirmed on 14 December 2026 that Dalil Tech owns the AMAN code and the Fluentx package.

## Decision

1. AMAN is a design and code reference only. VNTI has no build-time or run-time dependency on AMAN.
2. Capabilities are classified per docs/aman-reference/aman-capability-matrix.md: no Reuse-as-is items; Adapt items are re-implemented in VNTI namespaces, or copied file by file only after this ADR and the baseline are accepted.
3. Every copied file carries a provenance header and an entry in docs/aman-reference/reuse-register.md.
4. No shared package is extracted from AMAN for the pilot.

## Consequences

VNTI pays the cost of re-implementing adapted patterns, but avoids inheriting AMAN coupling (port, shift, transaction concepts) and AMAN security issues. AMAN stays unchanged.

## Alternatives considered

Extract shared packages from AMAN now: rejected, requires AMAN changes and the boundaries are not stable. Fork AMAN: rejected by SRS 9.1.1 constraint 3.
