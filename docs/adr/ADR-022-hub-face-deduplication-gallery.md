# ADR-022: Hub face deduplication gallery

Status: Superseded by ADR-030 and ADR-031 (15 December 2026). Ahmad dropped the face gallery ("just like APEC"); there is no Hub. Kept for history.
Date: 14 December 2026
Deciders: Ahmad (product owner and architect); participating governments for the legal basis

## Context

Ahmad requires one profile per person with no duplication (FR-ID-012). Name and date of birth cannot achieve this safely. SRS 1.1 prohibits cross-country 1:N biometric search by default (FR-BIO-005, 3.2) and keeps raw templates in approved biometric systems (FR-BIO-004).

## Decision

At profile enrolment the Hub runs a 1:N face comparison against enrolled profiles, preferring the chip face image (DG2). A candidate match blocks activation and creates a human review task; there is no automatic merge or refusal. Templates live in an approved biometric system behind a VNTI adapter in the Hub (mock with synthetic faces in development). The gallery is keyed by Traveller ID, has no country-facing search, and is used for no other purpose. SRS v1.2 records it as the only exception to FR-BIO-005.

Additions (v1.3, review H5): Passive Authentication runs in the Hub before DG2 enters the gallery; candidate duplicates go to a dedicated Hub reviewer role with its own queue and audit; acceptance is a match threshold plus a measured false-non-match rate on a synthetic gallery (AT-017), not "exactly one profile". Because face capture is allowed only in the native app, profile activation is mobile-only (assumed answer to review Q4). In M1 the flow runs with simulated faces; the real flow depends on the M6 mobile app.

## Consequences

The Hub holds biometric templates for every traveller, which is the most sensitive store in VNTI and a likely adoption question for governments (SRS 20, centralised data risk). Production needs an approved legal basis, controller and retention, a biometric system selection, accuracy testing across target demographics, and crypto-shredding on erasure. Country isolation is unaffected because nodes never reach the gallery.

## Alternatives considered

Document-number matching only: misses people with several passports or nationalities. Per-country galleries: cannot detect duplicates across the shared scheme. Vendor-held galleries: rejected in the research (docs/research/competitors-verification-screening.md section 5).
