# ADR-025: Pilot messaging without Kafka and Redis

Status: Accepted for the P0 pilot (Ahmad, 14 December 2026, "You can run it its fine"); implemented in the P0 pilot
Date: 14 December 2026
Amended by: ADR-043 (16 December 2026): Redis and Kafka are now optional, switched by configuration; off in the demo, on in production.
Deciders: Ahmad (product owner and architect)

## Context

ADR-011 chose Kafka (Confluent.Kafka) for asynchronous events and the stack lists Redis for caching. The P0 pilot runs one hub process and one process per node, each a modular monolith (ADR-001). Every asynchronous step in the pilot is either inside one process (workflow advance, traveller notification) or between deployments (hub to node and back), and ADR-011 already rules that cross-country messages never travel on Kafka.

## Decision

1. Every store has an `outbox_message` table written in the same transaction as the business change. A relay (BackgroundService) claims due rows with `FOR UPDATE SKIP LOCKED`, so replicas can run side by side, and retries with exponential backoff. After 50 attempts a row is parked (next attempt far in the future) and stays visible for an operator.
2. Messages addressed to `local` are dispatched in process to the handler registered for the message type, inside a new unit of work.
3. Messages to another deployment are signed as federation envelopes (ADR-023) and sent by HTTPS POST to `/federation/v1/messages` with content type `application/jose`.
4. Every handler declares its message type, purpose, store and accepted senders. The receiver checks all four and audits a rejection.
5. The receiver records `sender|messageId` in `inbox_message` in the same transaction as the handler, so a redelivered message has no second effect.
6. No Redis in the pilot. Token revocation and assertion replay state live in PostgreSQL or in process memory (verifier assertion ids, single instance).

## Consequences

The pilot needs PostgreSQL only. Delivery is at least once with idempotent handlers. Throughput is bounded by polling (default 1 second, with an in-process signal that wakes the relay after a commit) and HTTP round trips, which is ample for the pilot. When a store gains a second consuming service, or event volume needs partitioned consumers, Kafka per ADR-011 replaces step 2 behind the same outbox, and handlers stay unchanged. The in-memory assertion replay guard must move to PostgreSQL or Redis before a node runs more than one replica (tracked for M8).

## Alternatives considered

Kafka now: one more stateful service in every deployment with no consumer that needs it yet. Redis now: nothing in the pilot needs a shared cache. PostgreSQL LISTEN/NOTIFY: lower latency, but adds connection management for no pilot benefit.
