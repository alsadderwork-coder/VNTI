# ADR-019: Risk matrix reuse/adaptation decision

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 9.1.1 constraint 8 requires treating the AMAN risk matrix as configurable decision support and preserving separate dimensions.

## Decision

Adapt the rule-authoring pattern (condition tree, likelihood and severity placement, bilingual messages, category catalogue). Do not reuse the aggregation (single max score and colour) or the two-valued condition semantics, where unresolved inputs are evaluated like ordinary values (FlowConditionEvaluator.EvaluateRule). VNTI findings are per dimension with explicit missing and inconclusive outcomes (ADR-008). Within-dimension matrices remain optional officer decision support.

## Consequences

No universal score anywhere in VNTI.

## Alternatives considered

Reuse as-is: rejected; conflicts with SRS 5.7, FR-POL-006 and FR-SEC-008.
