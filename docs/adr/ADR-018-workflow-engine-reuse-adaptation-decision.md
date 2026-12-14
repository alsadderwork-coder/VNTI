# ADR-018: Workflow engine reuse/adaptation decision

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 8 makes AMAN's engine the primary candidate and requires evidence before a new engine is built.

## Decision

Adapt the definition model, condition operators, lifecycle, permitted-action rules, history semantics and designer UX. Rebuild the execution runtime in VNTI. Evidence: the AMAN runtime has no parallel or timer steps, a single execution pointer, cache-resident running instances, no country ownership and gaps in execution security; details in the AMAN assessment, kept outside this public repository.

## Consequences

One workflow platform in VNTI, informed by AMAN; AMAN unchanged.

## Alternatives considered

Extend AMAN engine in AMAN and consume it: requires AMAN changes and a runtime dependency (SRS 9.1.1).
