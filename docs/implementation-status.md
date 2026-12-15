# VNTI Implementation Status

Updated: 14 December 2026

## Milestones

| Milestone | Status | Notes |
|---|---|---|
| M0a Discovery and architecture | Approved by Ahmad (14 December 2026) | SRS v1.3 approved |
| M0b-1 Foundation skeleton | Merged (PR 1) | Results: `architecture/m0b-spike-results.md` |
| M0b-2 to M7, P0 pilot scope | Runs locally (PR 2) | Hub, nodes SA and AE, portals, ops console, simulators, Docker stack. Coverage below |
| P1 items buildable with simulators | Runs locally (PR 2) | KYC providers, chip Passive Authentication, financial evidence, API/PNR and movement compliance, staff administration, names and document types, case retention, Arabic and English (both portals), wallet issuance (OpenID4VCI, SD-JWT VC, Token Status List) and OpenID4VP presentation, policy simulation, disclosure log, notification templates, refunds and disputes, decision targets, carrier service level and fallback, adapter declarations. Coverage below |
| Native mobile app | Wallet built (PR 2), device work open | `Vnti.Wallet.Core` (OpenID4VCI issuance, OpenID4VP presentation and decline, tested end to end against a pilot node) and the .NET MAUI app `Platform/Mobile/Vnti.Wallet.App` (Android deep links, SecureStorage, share screen with per-claim consent); CI builds it for Android. Not done: device testing, iOS build, onboarding and NFC, QR scanner, hardware keys (hand-over O5, A24 to A27) |
| M8 hardening, buildable parts | Done (PR 2) | Replica-safe jobs and replay guard, trust rotation, revocation and locally pinned roots, optional federation mTLS, per-client sign-in rate limits behind proxies, portal CSP, Helm charts and Helmfile, backup and restore, threat model, onboarding runbook, load test (`deployment/`, `security/`). Not done: installation on the target cluster, MFA, external audit anchoring, SBOM and image signing |

## What the pilot does

Register with an email code, build a reusable profile (personal details, passport, simulated document, chip, liveness and face evidence, face deduplication), apply to several destinations in one submission (one independent application per destination, ADR-021), pay each destination through the payment simulator (signed webhook), automated checks (screening, SLTD), per-dimension policy findings without a score, auto-grant where the product allows it (never auto-refuse), officer claim, decision and information request, signed authorisation credential, carrier and border verification with private_key_jwt clients, re-link after a passport replacement, withdraw, revoke, suspend and reinstate, product versions published under dual control, duplicate review by a platform reviewer with dual control for confirming a duplicate, reconsideration of a refusal by a different supervisor, cross-country data requests decided by the source country with signed answers, operations dashboard and CSV period report per country, data export and data subject requests (correction, restriction, deletion with a hold period), message retention, hash-chained audit per store with verification. Walkthrough: `development/local-stack.md`.

## P0 requirement coverage

Done means implemented and covered by tests or the browser walkthrough. Partial means the core is there and the named part is missing.

| Area | Done | Partial | Not yet |
|---|---|---|---|
| Identity (FR-ID) | 001, 003 to 010, 013, 014, 017, 018 | | 002 MFA (deferred by Ahmad) |
| Destinations (FR-DST) | 001, 002, 003, 004, 005 | | |
| Applications (FR-APP) | 001 to 013 | 014 (reconsideration by a different supervisor within the product's window, once; an appeal to an outside body is not modelled) | |
| Payments (FR-PAY) | 002, 003, 004, 005, 006 (refunds, partial refunds, disputes and chargebacks from provider webhooks), 007, 010, 011, 013 | 008 and 012 (fee lines per destination; no separate platform fee settlement) | |
| Policy (FR-POL) | 001 to 009 | | |
| Credentials (FR-CRE) | 001 to 007, 010, 011, 013 | | |
| Federation (FR-FED) | 001 to 008, 010 | | |
| Integrations (FR-INT) | 001 (provider ports with simulators) | | |
| Audit and privacy (FR-AUD) | 001 to 010 | | |
| Notifications (FR-NOT) | 001, 002 (versioned templates per destination, event, language and channel; traveller's language), 003, 004, 005 | | |
| Administration (FR-ADM) | 002 to 004 | 001 (notification templates are configured in the officer portal; integration adapters are declared in deployment configuration and shown read-only, A10) | |

## P1 requirement coverage

Same meaning of Done and Partial as above. Assumptions behind each area are in `handover/assumptions-and-open-items.md` (A6 to A15).

| Area | Done | Partial | Not yet |
|---|---|---|---|
| Identity (FR-ID) | 015, 016 (chip Passive Authentication at the Hub, re-verified by the destination) | 011 (re-link after a passport change and Hub face deduplication; a change of nationality or name is a data subject correction, no dedicated continuity review) | |
| Biometrics (FR-BIO) | 001, 003, 004, 005, 006, 007, 008 | 002 (face only; fingerprint and iris not simulated) | |
| KYC providers (FR-KYC) | 001 to 007 (provider chosen by nationality, processing location and assurance per destination) | | |
| Security screening (FR-SEC) | 001 to 011 (in-node screening with official and commercial sources, possible match never refuses, hits kept with source, list version, attributes and resolution, re-screening, SLTD through the node) | | |
| Financial (FR-FIN) | 001 to 012, 014 to 016 | | 013 credit bureau (needs a lawful purpose and provider) |
| Destinations, applications, payments | DST-006 (several products per destination supported; seed has one each), APP-016 (automated grant recorded as automated), PAY-014 (standard and expedited decision targets per product, due date per case, queue ordered by due date, report of decisions within target) | PAY-009 (dashboard CSV per country with refunds, disputes and chargebacks; no settlement or tax) | |
| Policy (FR-POL) | 010 (simulation against synthetic cases before publication) | | |
| Credentials (FR-CRE) | 009 (signed status list usable offline until it expires), 012 (availability target and fallback per destination, published to the hub and served while the node is down) | 008 (OpenID4VCI issuance, SD-JWT VC and an OpenID4VP 1.0 verifier run by the node for registered verifiers; the native app, mdoc and the HAIP items are not built) | |
| Federation (FR-FED) | 009 (each country runs its own node deployment) | | |
| Movement (FR-MOV) | 001 to 015 (simulated feeds) | | |
| Integrations (FR-INT) | 003 (declaration per adapter: categories, direction, operations, data categories, availability, authentication, timeout, retry, retention, processing and storage locations; the declared timeouts are the ones used), 004, 005, 006 | 002 (adapters for every category except a national border-system write-back), 007 (integration availability on the dashboard per check kind) | |
| Audit (FR-AUD) | 011 (disclosure log with law-based withholding) | | |
| Notifications (FR-NOT) | | 006 (traveller and officer portals fully in Arabic and English; the operations console for platform staff is English only) | |
| Administration (FR-ADM) | | | 005 operator programme metrics (needs country agreements) |

## Known limits of the pilot

- Messaging is the PostgreSQL outbox and signed HTTP federation, no Kafka or Redis (ADR-025, accepted for the pilot).
- Federation mTLS is optional and off in the pilot; envelope signatures are the primary control. The pilot pins trust roots from the bundle; production pins them per deployment (`deployment/country-onboarding-runbook.md`).
- Hub and nodes can run several replicas: scheduled jobs take an advisory-lock lease per pass and verifier assertion ids are stored in the node database. The operations console runs one replica.
- Helm charts and the Helmfile are rendered and linted, not yet installed on a cluster.
- The wallet app has not been run on a device here (no Android SDK download in this environment); in the browser walkthrough the offer link shows in the traveller portal, and the wallet flows are covered by `WalletAppFlowTests`.
- Identity verification in the web portal uses a face token for the simulator. In production this runs in the mobile app with the provider SDK.

## How the governance features work

- Reconsideration (FR-APP-014): a product sets `reconsiderationDays` (SA 30, AE 14 in the seed). The traveller asks once within the window; the node opens a supervisor task; the supervisor who made the first decision cannot decide again. The decision is stored with stage `Reconsideration`, next to the initial one.
- Dual control (FR-AUD-010): a product version is submitted by one supervisor and approved by another before it is published. Confirming a duplicate identity needs two platform reviewers; clearing a false match needs one.
- Cross-country data requests (FR-FED-003 to 007): an officer asks another participating country about the applicant of one of its applications, with purpose, legal basis and scopes (application history, decision history, authorisation status). The hub maps the requester's subject id to the source country's own and keeps a routing record only. A supervisor of the source country releases a subset of the scopes or refuses. The answer is a JWS signed with the source node's federation key and checked by the requester against the trust bundle, so the hub relays it but cannot change it. Both nodes keep the request and audit the request, receipt, decision and answer.
- Data subject requests (FR-AUD-007, FR-ID-013): the traveller downloads everything the hub keeps (including the disclosure log and cross-country requests about them) and asks for correction, restriction or deletion. A platform reviewer decides. An approved deletion suspends the profile and deactivates the account at once; the retention job erases the vault's personal data after `Retention:DeletionHoldDays` (30). Destinations keep their own records under their own law.
- Retention (FR-AUD-004): `Retention:MessagingDays` (30) for dispatched outbox rows and inbox ids per store, and the deletion hold above. Settings are per deployment, so each country sets its own.
- Reports (FR-ADM-003, 004): supervisors see the dashboard for their own country only and can export a CSV for a period.

## Assumptions

- Travellers see cross-country requests about them in their data export. Some destinations may need to withhold this (for example during a security check); that needs a per-country legal answer before production.
- A cross-country request is routed to the source country even when the traveller never applied there; the source country then holds no records and decides what to answer. The hub never tells the requester on its own whether a relationship exists.

Every other assumption made while finishing the roadmap is in `handover/assumptions-and-open-items.md`.

Review questions 2, 4, 5, 7 and 8 use the recommended answers: MFA and OIDC deferral recorded in the SRS; onboarding activation is mobile-only; wallet issuance with OpenID4VCI and HAIP sized for M5; carrier check feeds an existing board or no-board system where one exists, fallback set per destination; platform fee as a fee line inside each destination's payment order, subject to treasury agreement.

The AMAN assessment (`docs/aman-reference`) is kept in the project folder, not in this public repository (Ahmad, 14 December 2026). No AMAN code has been copied.
