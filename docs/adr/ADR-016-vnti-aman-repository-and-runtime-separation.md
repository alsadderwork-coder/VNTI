# ADR-016: VNTI/AMAN repository and runtime separation

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 9.1.1 constraints 1 to 6 and CLAUDE.md section 2.

## Decision

Separate VNTI repository, pipelines, environments, databases, brokers, caches, buckets, IdP realms and secrets. Architecture tests forbid Aman.* references and AMAN domain terms. Network policies deny VNTI egress to AMAN namespaces. See docs/architecture/aman-vnti-boundary.md.

## Consequences

Clear ownership; no accidental coupling.

## Alternatives considered

Mono-repository with AMAN: rejected by SRS default recommendation.
