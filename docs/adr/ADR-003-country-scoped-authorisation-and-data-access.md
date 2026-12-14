# ADR-003: Country-scoped authorisation and data access

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 9.6 requires country identity from authenticated claims and server grants, never from caller input, and enforcement at API, service, data, search, cache, messaging, storage and audit layers. AMAN scope resolution falls back to a header and filters data per query (aman-identity-access-assessment).

## Decision

An immutable CountryContext is built once per request from the validated token issuer (the node's own token service, bound to one country) and membership grant. Node hosts accept only their own country. Enforcement layers: endpoint capability permission, application-service ownership and purpose guards (ABAC), store-bound data access, database country_code CHECK constraint, key separation, topic ACLs, cache key prefixes, network policies, audit of every denial. Negative tests for AT-004 and AT-015 are part of the foundation milestone.

## Consequences

More configuration per node; strong guarantees by construction.

## Alternatives considered

Row-level security in one shared database as the primary control: rejected as primary (SRS 9.5 calls it defence in depth only); usable as an extra layer if Pattern B ever uses a shared database.
