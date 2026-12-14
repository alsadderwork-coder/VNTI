# ADR-012: API/PNR versus actual border movement model

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

FR-MOV-001 to 015 require separate models for expected itinerary, airline events and actual border events, with no inference of travel or overstay.

## Decision

Separate tables and event types: ExpectedMovement (API, PNR as separate sources), AirlineOperationalEvent, ActualBorderMovement (authoritative national source only). Unique (source_system, source_event_id). Corrections and reversals as new events. Reconciliation produces discrepancies, never violations. Missing exit yields inconclusive.

## Consequences

Phase 3 work; schemas reserved early to avoid later merging.

## Alternatives considered

Single movement event table with a type column: rejected, encourages mixing (AT-011).
