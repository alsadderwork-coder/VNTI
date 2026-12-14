# ADR-015: Deployment options: dedicated national instance versus isolated shared tenant

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 9.5 and FR-FED-009 require both patterns without hardcoding one.

## Decision

A National Node is the unit of deployment for a country. Pattern A: node runs in the country's environment with its own database, keys, Kafka, Redis, storage and IdP realm or IdP. Pattern B: node runs in the shared cluster in its own namespace with its own credentials, database, bucket, topic prefix, keys and network policy. Same images and charts; values per country.

Change data capture replication (the AMAN sync pattern) is allowed only inside one country's deployment boundary, for example from a node to that country's own national system, under that country's approval. It never crosses a country boundary or reaches the hub (ADR-002). If used, payload logging is off, the Kafka Connect and sink connections use TLS, and the replicated columns are an explicit allowlist.

## Consequences

Per-country operational footprint even in Pattern B. Acceptable for a pilot of two or three countries; revisit consolidation if many small countries join.

## Alternatives considered

Shared node serving all countries in Pattern B: rejected (see ADR-002).
