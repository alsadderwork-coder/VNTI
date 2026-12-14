# VNTI Implementation Status

Updated: 14 December 2026

## Milestones

| Milestone | Status | Notes |
|---|---|---|
| M0a Discovery and architecture | Approved by Ahmad (14 December 2026) | SRS v1.3 approved |
| M0b-1 Foundation skeleton | Merged (PR 1) | Results: `architecture/m0b-spike-results.md` |
| M0b-2 to M7, P0 pilot scope | Runs locally (PR 2, in progress) | Hub, nodes SA and AE, portals, ops console, simulators, Docker stack. Coverage below |
| Native mobile app, wallet issuance | Not started | Waiting for Ahmad's choice of mobile framework and wallet standards |
| M8 hardening | Not started | Out of the pilot scope by Ahmad's decision |

## What the pilot does

Register with an email code, build a reusable profile (personal details, passport, simulated document, chip, liveness and face evidence, face deduplication), apply to several destinations in one submission (one independent application per destination, ADR-021), pay each destination through the payment simulator (signed webhook), automated checks (screening, SLTD), per-dimension policy findings without a score, auto-grant where the product allows it (never auto-refuse), officer claim, decision and information request, signed authorisation credential, carrier and border verification with private_key_jwt clients, re-link after a passport replacement, withdraw, revoke, suspend and reinstate, product versions with publish, duplicate review by a platform reviewer, hash-chained audit per store with verification. Walkthrough: `development/local-stack.md`.

## P0 requirement coverage

Done means implemented and covered by tests or the browser walkthrough. Partial means the core is there and the named part is missing.

| Area | Done | Partial | Not yet |
|---|---|---|---|
| Identity (FR-ID) | 001, 003, 004, 007, 008, 009, 010, 017, 018 | 005 and 006 (one name set and one active passport at a time), 013 (traveller edits details; no correction request with before and after review), 014 (profile and evidence view; no disclosure log) | 002 MFA (deferred by Ahmad) |
| Destinations (FR-DST) | 001, 002, 003, 004, 005 | | |
| Applications (FR-APP) | 001 to 012 | 013 (records kept; no retention rules) | 014 reconsideration and appeal |
| Payments (FR-PAY) | 002, 003, 004, 005, 007, 010, 011, 013 | 006 (paid, declined, pending; no refunds), 008 and 012 (fee lines per destination; no separate platform fee settlement) | |
| Policy (FR-POL) | 001 to 009 | | |
| Credentials (FR-CRE) | 001 to 005, 007, 010, 011, 013 | | |
| Federation (FR-FED) | 001, 002, 007, 008, 010 | | 003 to 006 cross-country data requests |
| Integrations (FR-INT) | 001 (provider ports with simulators) | | |
| Audit and privacy (FR-AUD) | 001, 002, 003, 005, 006, 008, 009 | | 004 retention, 007 data subject requests, 010 dual control |
| Notifications (FR-NOT) | 001, 003, 004, 005 | 002 (fixed texts, not configurable per destination) | |
| Administration (FR-ADM) | | 001 (products and verifiers; officer accounts are seeded, no user management screen) | 002 platform administration, 003 dashboards, 004 reports |

## Known limits of the pilot

- Messaging is the PostgreSQL outbox and signed HTTP federation, no Kafka or Redis (ADR-025, proposed).
- Federation transport has no mTLS; trust entries cannot yet be revoked or rotated (ADR-023 notes).
- The verifier assertion replay guard is in memory: one node replica only.
- No timers yet: information requests do not expire, authorisations are not marked expired by a job (verification still checks the validity dates), re-screening (P1) is not scheduled.
- Identity verification in the web portal uses a face token for the simulator. In production this runs in the mobile app with the provider SDK.

## Assumptions

Review questions 2, 4, 5, 7 and 8 use the recommended answers: MFA and OIDC deferral recorded in the SRS; onboarding activation is mobile-only; wallet issuance with OpenID4VCI and HAIP sized for M5; carrier check feeds an existing board or no-board system where one exists, fallback set per destination; platform fee as a fee line inside each destination's payment order, subject to treasury agreement.

The AMAN assessment (`docs/aman-reference`) is kept in the project folder, not in this public repository (Ahmad, 14 December 2026). No AMAN code has been copied.
