# ADR-008: Policy versioning and explainable assessment

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

FR-POL-001 to 010 and SRS 5.7 require per-destination, versioned, effective-dated, explainable rules, separate dimensions and no universal score.

## Decision

DestinationPolicyVersion holds rules grouped by dimension. Rule: condition tree, required facts, kind (legal constraint or discretionary), outcome on match, outcome on missing input (never pass), explanation templates, auto-outcome authorisation with legal reference. Evaluation writes one AssessmentFinding per rule with evidence references and confidence. No cross-dimension aggregate. Publication requires two approvers. Simulation against synthetic cases before publication.

## Consequences

Officers see findings per dimension; workflows branch on findings.

## Alternatives considered

AMAN max-score and colour aggregation: rejected (ADR-019).
