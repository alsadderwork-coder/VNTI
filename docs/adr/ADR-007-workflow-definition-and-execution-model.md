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

## Implementation note (15 December 2026)

Built in the node runtime (`SvcWorkflowRuntime`) after Ahmad approved the workflow gaps on 15 December 2026:

- Business activities are a general `activity` step (screening, sltd, chipVerification, identityEvidence, financialEvidence, payment). Each records its result (passed, review, failed, unavailable) as a check on the case; a `branch` step can test one activity, and the policy rule `activityPassed` reads the same results. The older `externalCheck` step stays as an alias for published definitions.
- `parallel` starts two or more branches; each branch is a chain of activities, timers and waits that ends at the parallel step's join. Policy, branch, nested parallel and payment steps are not allowed in a branch, which keeps the join simple and the evaluation of findings in one place.
- `timer` and `waitForEvent` store a wait row and fire from the node's scheduled job; a wait for an event may time out to another step. Officers and integrations signal events through the node API; system events such as `paymentConfirmed` are reserved.
- A product can set `feeDue: "workflow"` to collect the fee in a payment activity instead of at submission.
- A visual designer in the officer portal edits the same JSON definition; the node validates it on save (acyclic, every path ends, a human task exists, branch rules).

Not built: sub-workflows (not approved), escalation steps, evidence requests as a step type (officers use information requests). Assumptions: hand-over A32 and A33.
