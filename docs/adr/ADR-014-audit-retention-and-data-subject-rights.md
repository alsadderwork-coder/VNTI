# ADR-014: Audit, retention and data-subject rights

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

FR-AUD-001 to 010 require append-only, tamper-evident audit with defined fields, retention by category and jurisdiction, and data-subject rights.

## Decision

Audit event table per store, insert-only, hash-chained (prev_hash, hash over canonical content), chain heads anchored periodically to the hub platform audit. Fields per FR-AUD-003 plus purpose and classification. Retention policies as versioned configuration executed by a worker. Personal fields in the vault encrypted with per-traveller data keys to allow crypto-shredding where law permits. AMAN ChangeTrail pattern adapted for before/after history of profile corrections.

## Consequences

Audit verification tooling required. Deletion semantics need legal confirmation (srs-analysis A6).

## Alternatives considered

AMAN ChangeTrail as the audit log: rejected; not tamper-evident and lacks required fields.
