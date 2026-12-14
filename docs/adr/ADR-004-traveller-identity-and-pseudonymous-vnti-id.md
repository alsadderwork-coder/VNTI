# ADR-004: Traveller identity and pseudonymous VNTI ID

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

FR-ID-003 requires a random identifier not derived from personal data; FR-ID-010 to 012 require document history, continuity and duplicate prevention without automatic merge.

## Decision

traveller_id is a random UUID (UUIDv7 acceptable). Nodes receive a per-destination pseudonymous subject id derived and stored by the vault, so destinations cannot correlate records by id. Document numbers are field-encrypted; exact matching uses a keyed HMAC. Identity links have states (proposed, confirmed, rejected) and merge or split requires dual control.

SRS v1.2 (14 December 2026): the per-destination subject id is now a normative requirement (FR-ID-018); the mapping lives only in the Hub vault. One person has exactly one profile (FR-ID-012), enforced by the Hub face deduplication check in ADR-022. A profile holds several travel documents over time; every application and authorisation binds to exactly one document and moves to "requires re-link" when that document stops being valid (FR-ID-017).

## Consequences

VNTI issues no shared identifier across destinations. Destinations can still correlate by document number, which they receive for screening and carrier checks, so pseudonymous ids reduce correlation but do not prevent it (v1.3, review M1). Vault must provide a mapping service for authorised operations.

## Alternatives considered

Passport number or deterministic hash as key: forbidden by SRS 5.2 and 10.2.
