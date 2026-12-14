# ADR-011: Kafka event envelope and idempotency

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 9.7 defines the envelope and requires idempotent consumers, dead-letter handling and minimised payloads. AMAN uses MassTransit 8.4 with a Kafka rider; MassTransit v9 is a commercial release.

## Decision

Confluent.Kafka (Apache-2.0) behind a thin VNTI publisher and consumer. Transactional outbox table per store; relay publishes. Inbox table records processed eventId per consumer. Topic prefixes per store owner, ACLs per principal, partition by aggregate id. Dead-letter topic per consumer group with redacted payload and controlled replay. Cross-country events never travel on Kafka; they go through the gateway.

## Consequences

Some plumbing to write; no framework licence exposure.

## Alternatives considered

MassTransit v8: open-source but end of support not verified; v9 commercial. Rebus/RabbitMQ: viable, but the SRS names Kafka.
