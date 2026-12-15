# VNTI Implementation Status

Updated: 15 December 2026

## Milestones

| Milestone | Status | Notes |
|---|---|---|
| M0a Discovery and architecture | Approved by Ahmad (14 December 2026) | SRS v1.3 approved |
| M0b-1 Foundation skeleton | Merged (PR 1) | Results: `architecture/m0b-spike-results.md` |
| M0b-2 to M7, P0 pilot scope | Runs locally (PR 2) | Hub, nodes SA and AE, portals, ops console, simulators, Docker stack. Coverage below |
| P1 items buildable with simulators | Runs locally (PR 2) | KYC providers, chip Passive Authentication, financial evidence, API/PNR and movement compliance, staff administration, names and document types, case retention, Arabic and English (both portals), wallet issuance (OpenID4VCI, SD-JWT VC, Token Status List) and OpenID4VP presentation, policy simulation, disclosure log, notification templates, refunds and disputes, decision targets, carrier service level and fallback, adapter declarations. Coverage below |
| Native mobile app | Android traveller app built (PR 4), device work open | `Platform/Mobile/Vnti.Wallet.App` is the full traveller app on Android (ADR-027): registration and sign-in, profile, passport by MRZ scan (ML Kit) or typing, ePassport chip read by NFC (`Vnti.Mrtd`: BAC and PACE, tested against a simulated chip and the Doc 9303 examples; the Hub runs Passive Authentication on EF.SOD and DG1), selfie through the KYC simulator, catalogue and multi-destination apply, payment in the browser, tracking, information requests, withdrawal and reconsideration, wallet with QR scanning, authorisation code issuance and Keystore-attested keys. Server side: HAIP 1.0 issuance (ES256 with x5c, PAR, PKCE, DPoP, client and key attestation, Hub as wallet provider) and verifier (signed `request_uri`, `x509_hash`, `direct_post.jwt`). CI builds the APK. Not done: devices, real passports, iOS, mdoc (hand-over O5, A34 to A45) |
| Backend round (15 December 2026) | Runs locally (PR 3) | The gaps Ahmad listed: identity continuity (FR-ID-011), fingerprint and iris (FR-BIO-002), border write-back and per-adapter health (FR-INT-002, 007), fee ledger and settlement report (FR-PAY-008, 009, 012), adapter settings under dual control (FR-ADM-001); and the workflow gaps: business-activity steps (chip, evidence, screening, SLTD, payment), parallel branches, timers, wait-for-event, fee due in the workflow, and a visual designer in the officer portal. Sub-workflows are not built (not approved) |
| ABTC alignment (15 December 2026) | Merged (PR 5) | SRS v1.4 section 6.17 and ADR-028: optional home-country attestation (issued by the citizen's own country, re-verified by the destination's `homeAttestation` activity), combined card in the portal (printable) and the Android app, participation tiers with lanes-only refusal, fast-track entitlement in the credential, verification answer and border write-back, select all and priority, employer with change review, expiry reminder and one-step renewal, lost-device wallet reset, screenshot blocking and moving watermark in the app. Tests: `AbtcAlignmentTests` (end to end), `AbtcAlignmentRulesTests`. Not built: physical card, lanes-only border verification of other issuers (O6), FR-ADM-005 |
| AMAN design and demo data (15 December 2026) | Merged (PR 6) | ADR-029: AMAN light theme, DM Sans and sidebar frame in both portals, sign-in pages with a development-only test-user list (portals and ops console), 12 demo travellers with applications and officer decisions seeded through the public APIs by the simulators. Not changed: page content, the ops console styling |
| No central Hub (15 December 2026, ADR-031, SRS v1.6) | Merged (PR 7) | The Hub code now runs once per member country as its traveller home service (`home:CC`) with its own databases, traveller portal and operations console; nodes answer only the home that sent each application; publications go to every member in the signed member directory; KYC and identity continuity through the home country's provider, face gallery removed, exact keyed duplicate check per home; non-member nationals register with the member visited last. Not built: destination identity check (FR-KYC-010), Hub-to-Home renaming, catalogue republish when a member joins. Hand-over A58 to A63, O7 |
| Operator fee, country projects, member lists (15 December 2026, ADR-032, SRS v1.7) | Merged (PR 8) | `Platform/Business/Vnti.Business.JM` and `.TT` hold each country's adapters, selected by the deployment's country; operator platform fee from a schedule signed with the operator root, added to every charged quote; signed platform settlement statement per node; every node and home service publishes its member list and pulls and verifies its peers'. Not built: a console page for the statement and for pinning a new member's root. Hand-over A64 to A71 |
| Market entry and Caribbean demo countries (15 December 2026, ADR-033, SRS v1.8) | Merged (PR 9) | National ID card as travel document (TD1 MRZ, per-destination document choice), link to a national ETA or eVisa (registration with retry, signed national revocation, `pending-national`), legal-basis register gating publication and intake, lane enrolment without visa effect, lane recognition of other members' credentials at the border (issuer status list read live). Demo countries: Jamaica and Trinidad and Tobago replace SA and AE everywhere, Barbados (lanes only) in the default stack, Guyana, Bahamas, Haiti, Suriname and Belize under compose profile `caribbean-all`; eight `Vnti.Business.<CC>` projects. Assumptions A72 to A80, open item O8 |
| First-time visitors (15 December 2026, ADR-034, SRS v1.9) | Merged (PR 9) | A non-member national who never visited a member registers as a first-time visitor; workflow activity `destinationIdentity` (the destination's own provider session, signed result, run waits) and branch condition `firstVisit`, in the designer; lower assurance (no fast-track lanes by default, intake can refuse), first arrival flagged at the border, upgrade to visited at the first recorded entry. Traveller portal and Android app: registration choice and "Verify my identity" link. Assumptions A81 to A87, open item O9 |
| Potential member countries page (15 December 2026) | Merged (PR 9) | Public page `/potential-countries` in both portals, linked from the sign-in page menu, no sign-in needed. Rendered entirely from `Platform/Frontplane/packages/ui/src/potential-countries/potential-countries.json` (research data v2.0, contract in the README beside it): overview (KPI tiles, country market score chart, region cards, key findings), countries table with filters and expandable detail, supporting agreements by category, benchmark cards and feature matrix, caveats. Frame in English and Arabic; research content in English. A new data version is a file replacement, no code change |
| Card issuance (15 December 2026, ADR-035, SRS v2.0) | Merged (PR 10) | Workflow activity `cardIssuance` (in the designer and every seed product that takes applications, after the grant and the human task); the home service issues the VNTI pre-clearance card per traveller and travel document, shows it on the wallet card (portal and app) and, where the country prints cards, orders the printed card from the simulated bureau (`/print`), follows the order in its scheduled job and reprints on request. Assumptions A88 to A95, open item O10 |
| Hosted demo on Hostinger (15 December 2026, ADR-036) | Runs locally (this round, not merged) | `docker-compose.hosted.yml` overlay: Caddy with automatic HTTPS per subdomain of one domain, no other published ports, `Vnti.DevSetup --public-domain`, Staging environment, Secure cookies, optional demo gate, nightly backup and restore scripts, smoke test against the public addresses. Runbook `deployment/hostinger.md`. Verified with a local CA (smoke test, browser sign-in, backup and restore); a real domain and Let's Encrypt not yet. Consent now states home-country visibility (ADR-037) |
| Sealed destination answers (ADR-037 decision 2, 15 December 2026) | Built (this round, not merged) | Node key for sealed answers in its root-signed entry; home seals on receipt where `Home:SealedAnswers` is on and stores only the JWE; the Android app seals itself; node opens on intake. Tests: `SealedAnswersTests` (unit and integration). Open: root pinning in the app (O13) |
| M8 hardening, buildable parts | Done (PR 2) | Replica-safe jobs and replay guard, trust rotation, revocation and locally pinned roots, optional federation mTLS, per-client sign-in rate limits behind proxies, portal CSP, Helm charts and Helmfile, backup and restore, threat model, onboarding runbook, load test (`deployment/`, `security/`). Not done: installation on the target cluster, MFA, external audit anchoring, image signing (package SBOMs and Grype scan run in CI since PR 10) |

## What the pilot does

Register with an email code, build a reusable profile (personal details, passport, simulated document, chip, liveness and face evidence, face deduplication), apply to several destinations in one submission (one independent application per destination, ADR-021), pay each destination through the payment simulator (signed webhook), automated checks (screening, SLTD), per-dimension policy findings without a score, auto-grant where the product allows it (never auto-refuse), officer claim, decision and information request, signed authorisation credential, carrier and border verification with private_key_jwt clients, re-link after a passport replacement, withdraw, revoke, suspend and reinstate, product versions published under dual control, duplicate review by a platform reviewer with dual control for confirming a duplicate, reconsideration of a refusal by a different supervisor, cross-country data requests decided by the source country with signed answers, operations dashboard and CSV period report per country, data export and data subject requests (correction, restriction, deletion with a hold period), message retention, hash-chained audit per store with verification. Walkthrough: `development/local-stack.md`.

## P0 requirement coverage

Done means implemented and covered by tests or the browser walkthrough. Partial means the core is there and the named part is missing.

| Area | Done | Partial | Not yet |
|---|---|---|---|
| Identity (FR-ID) | 001, 003 to 010, 013, 014, 017, 018 | | 002 MFA (deferred by Ahmad) |
| Destinations (FR-DST) | 001, 002, 003, 004, 005 | | |
| Applications (FR-APP) | 001 to 013 | 014 (reconsideration by a different supervisor within the product's window, once; an appeal to an outside body is not modelled) | |
| Payments (FR-PAY) | 002, 003, 004, 005, 006 (refunds, partial refunds, disputes and chargebacks from provider webhooks), 007, 008 and 012 (each fee line names its recipient, government or platform, its account code and included tax rate; exemptions by nationality; an append-only fee ledger per node), 010, 011, 013 | | |
| Policy (FR-POL) | 001 to 009 | | |
| Credentials (FR-CRE) | 001 to 007, 010, 011, 013 | | |
| Federation (FR-FED) | 001 to 008, 010 | | |
| Integrations (FR-INT) | 001 (provider ports with simulators) | | |
| Audit and privacy (FR-AUD) | 001 to 010 | | |
| Notifications (FR-NOT) | 001, 002 (versioned templates per destination, event, language and channel; traveller's language), 003, 004, 005 | | |
| Administration (FR-ADM) | 001 (notification templates and integration adapter settings in the officer portal; an adapter change, on or off and its timeout, applies only after a second administrator or supervisor approves it; endpoints and credentials stay in deployment configuration, A20), 002 to 004 | | |

## P1 requirement coverage

Same meaning of Done and Partial as above. Assumptions behind each area are in `handover/assumptions-and-open-items.md` (A6 to A15).

| Area | Done | Partial | Not yet |
|---|---|---|---|
| Identity (FR-ID) | 011 (continuity on a passport renewal or a change of name or nationality: the home country's KYC provider confirms the same holder against the previous verified document, plus the chip; clean cases resolve on their own, the rest go to the home service's reviewer, A28, ADR-031), 015, 016 (chip Passive Authentication at the home service, re-verified by the destination) | | |
| Biometrics (FR-BIO) | 001, 002 (fingerprint and iris sent only to a provider that declares them, otherwise recorded as not checked; products can require them, A29), 003, 004, 005, 006, 007, 008 | | |
| KYC providers (FR-KYC) | 001 to 007 (provider chosen by nationality, processing location and assurance per destination) | | |
| Security screening (FR-SEC) | 001 to 011 (in-node screening with official and commercial sources, possible match never refuses, hits kept with source, list version, attributes and resolution, re-screening, SLTD through the node) | | |
| Financial (FR-FIN) | 001 to 012, 014 to 016 | | 013 credit bureau (needs a lawful purpose and provider) |
| Destinations, applications, payments | DST-006 (several products per destination supported; seed has one each), PAY-009 (settlement report per node and period: lines per recipient and account with included tax, reconciled against the payment provider's settlement, CSV treasury export, A31), APP-016 (automated grant recorded as automated), PAY-014 (standard and expedited decision targets per product, due date per case, queue ordered by due date, report of decisions within target) | | |
| Policy (FR-POL) | 010 (simulation against synthetic cases before publication) | | |
| Credentials (FR-CRE) | 009 (signed status list usable offline until it expires), 012 (availability target and fallback per destination, published to the hub and served while the node is down) | 008 (OpenID4VCI issuance, SD-JWT VC and an OpenID4VP 1.0 verifier run by the node for registered verifiers; the native app, mdoc and the HAIP items are not built) | |
| Federation (FR-FED) | 009 (each country runs its own node deployment) | | |
| Movement (FR-MOV) | 001 to 015 (simulated feeds) | | |
| Integrations (FR-INT) | 002 (adapters for every category including the national border-system write-back of each authorisation change, retried with backoff, A30), 003 (declaration per adapter: categories, direction, operations, data categories, availability, authentication, timeout, retry, retention, processing and storage locations; the timeout in force is applied per call), 004, 005, 006, 007 (availability per adapter from every call: state, 24-hour success rate and last failure on the officer dashboard and the operations console) | | |
| Audit (FR-AUD) | 011 (disclosure log with law-based withholding) | | |
| Notifications (FR-NOT) | | 006 (traveller and officer portals fully in Arabic and English; the operations console for platform staff is English only) | |
| Administration (FR-ADM) | | | 005 operator programme metrics (needs country agreements) |
| Programme features (FR-PRG, v1.4) | 001 to 011 (A46 to A53) | | |

## Workflow runtime (ADR-007 update, 15 December 2026)

A product's workflow is a list of steps edited in the officer portal's visual designer (or as JSON) and validated by the node on save. Step types: activity (screening, sltd, chipVerification, identityEvidence, financialEvidence, homeAttestation, payment), policy, branch (all findings satisfied, or one activity passed), humanTask, autoGrant, timer, waitForEvent (with an optional timeout path), parallel (branches of activities and waits that end at one join step) and end. `feeDue: "workflow"` moves payment from submission into the workflow as a payment activity that waits for the provider's confirmation. Waits are stored rows fired by the node's scheduled job; an officer or an integration signals a named event; withdrawing a case cancels its waits. Automation still never refuses. Not built: sub-workflows (not approved), policy or branch steps inside a parallel branch, nested parallel steps.

## Known limits of the pilot

- Messaging is the PostgreSQL outbox and signed HTTP federation, no Kafka or Redis (ADR-025, accepted for the pilot).
- Federation mTLS is optional and off in the pilot; envelope signatures are the primary control. The pilot pins trust roots from the bundle; production pins them per deployment (`deployment/country-onboarding-runbook.md`).
- Hub and nodes can run several replicas: scheduled jobs take an advisory-lock lease per pass and verifier assertion ids are stored in the node database. The operations console runs one replica.
- Helm charts and the Helmfile are rendered and linted, not yet installed on a cluster.
- The wallet app has not been run on a device here (no Android SDK download in this environment); in the browser walkthrough the offer link shows in the traveller portal, and the wallet flows are covered by `WalletAppFlowTests`.
- Identity verification in the web portal uses a face token for the simulator. In production this runs in the mobile app with the provider SDK.

## How the governance features work

- Reconsideration (FR-APP-014): a product sets `reconsiderationDays` (JM 30, TT 14 in the seed). The traveller asks once within the window; the node opens a supervisor task; the supervisor who made the first decision cannot decide again. The decision is stored with stage `Reconsideration`, next to the initial one.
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
