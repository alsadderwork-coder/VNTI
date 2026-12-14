# ADR-007: Workflow definition and execution model

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 8 lists required elements and rules. AMAN definition model fits; AMAN runtime lacks parallel, timers, human task queues, durable long-running instances and concurrency control (aman-workflow-assessment).

## Decision

Typed declarative JSON definition, validated against a VNTI schema at save and publish; immutable once published; instance snapshots the fully resolved definition. Runtime: PostgreSQL-persisted instance with version column, append-only execution table, multiple tokens for parallel branch and join, step types including human task (queue, assignee, due date, SLA, priority), timer, wait-for-event, evidence request, policy evaluation, escalation and manual override. External work is requested through the outbox and resumed by events. The engine calls application-service operations for state changes. Mandatory legal checks cannot be bypassed (publish-time validation).

## Consequences

A VNTI-owned engine of moderate size; spike required before M2 feature work.

## Alternatives considered

Reuse AMAN runtime: rejected (see ADR-018). Third-party engine: not selected; outside stack, revisit only if the spike fails.
