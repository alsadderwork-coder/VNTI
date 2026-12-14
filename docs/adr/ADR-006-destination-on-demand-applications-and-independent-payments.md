# ADR-006: Destination-on-demand applications and independent payments

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 2.4, FR-APP-001 to 003 and FR-PAY-001 to 012 require one application, fee, payment order, workflow and decision per destination.

## Decision

DestinationApplication and PaymentOrder live in the destination node. A payment order references exactly one application and the destination's merchant configuration, created from server-side fee schedules. Payment state is separate from application state (srs-analysis A2). Webhooks terminate at the node with durable idempotency. Platform fees are separate ledger lines.

SRS v1.2 (14 December 2026): fees are dynamic fee lines (amount rule, beneficiary, refund rule; variable by product, nationality, category and processing tier) configured in the node without deployment (FR-PAY-001). The accepted quote with its line breakdown and configuration version is stored immutably with the application (FR-PAY-013). Expedited processing is an optional tier with its own fee line and SLA, never different decision rules (FR-PAY-014). A multi-destination submission creates one payment order per destination (ADR-021).

## Consequences

No cross-destination payment reuse is possible by construction (AT-003).

## Alternatives considered

Hub-level payment wallet: out of scope per SRS 3.2.
