# VNTI SRS v1.1 Analysis

Document: VNTI Milestone 0
Date: 14 December 2026
Status: Draft for approval
Source: `docs/VNTI-SRS-001.md` v1.1, read in full (2,706 lines)

## 1. Understanding

Business objective: one reusable traveller identity profile, from which a traveller applies separately to each participating destination; each destination owns its rules, fees, workflow, decision and authorisation; evidence is reused only where valid, permitted and accepted; no universal clearance; national data sovereignty preserved.

Functional areas (SRS 6): identity and profile (FR-ID), biometrics (FR-BIO), KYC hub (FR-KYC), security screening (FR-SEC), financial capacity and reliability (FR-FIN), destination catalogue (FR-DST), applications and workflow (FR-APP), fees and payments (FR-PAY), policy studio and assessment (FR-POL), credential (FR-CRE), federation (FR-FED), movement and compliance (FR-MOV), integration hub (FR-INT), audit and privacy (FR-AUD), notifications (FR-NOT), administration and reporting (FR-ADM).

Pilot scope (Phase 1, P0): profile, identity verification (mock), destination applications, fees with payment sandbox, configurable workflow, officer review and decision, digital credential, audit, federation simulator, country isolation. P1 adds real KYC, biometrics, screening, financial OCR, movement and compliance.

Actors (SRS 4): traveller, traveller representative, home/issuing authority, destination authority, immigration officer, security officer, financial officer, biometric/KYC provider, border-control system, airline API/PNR source, VNTI operator, country administrator, platform security administrator, auditor, payment provider.

Core invariants extracted (used as architecture tests later):
1. An application belongs to exactly one destination; its ID, fee, payment, workflow, policy version, decision and authorisation belong to that destination (2.4, FR-APP-002, FR-PAY-003, FR-PAY-007).
2. Country context derives from authenticated claims and server grants only (9.6).
3. No cross-country search of any kind (FR-FED-002); cross-country data only through a purpose-bound, source-approved request (FR-FED-003 to 006).
4. Unavailable or missing is never "clear" or "pass" (FR-SEC-008, FR-POL-006, FR-MOV-010).
5. Possible matches and ambiguous results never auto-deny (FR-SEC-003, FR-POL-008).
6. Evidence, submission snapshots, published workflow and policy versions, payment ledger, movement events and audit are immutable or append-only (10.2).
7. No raw biometric templates or bank statements in events, credentials or cross-country responses by default (FR-FED-007, 9.7).
8. Platform staff have no default access to national case content (FR-FED-010).

## 2. Ambiguities, contradictions and missing requirements

Each item states the proposed provisional assumption (SRS 18.1 rule 22) and who must decide.

| # | Issue | SRS references | Provisional assumption | Decision owner |
|---|---|---|---|---|
| A1 | Who controls the reusable traveller profile, and where it resides, when destinations run dedicated national instances (Pattern A). The SRS makes profile reusable across destinations and also says national records stay under national control, but never names the profile's controller or residency | 1, 5.1, 9.5, 19 | Profile and reusable evidence live in a Traveller Vault operated by the VNTI operator in the Platform Hub, separate from every destination store. Destinations receive a consented submission package; they never query the vault | Ahmad, then operator and participating governments |
| A2 | Application status list mixes payment states with case states, while fee timing is configurable | FR-APP-007, FR-PAY-012 | Separate `application_status` (case lifecycle) from `payment_status` (per payment order); "payment-pending" and "paid" become derived display states | Ahmad (product) |
| A3 | Who signs the profile-level credential (identity assurance) and whether a platform-issued identity assurance claim is acceptable to destinations | FR-CRE-001, 5.6 | Two credential types: a destination authorisation credential signed by the destination's key; an optional identity-assurance attestation signed by the operator key, which destinations may ignore | Ahmad, operator, destinations |
| A4 | Credential format and status mechanism are unspecified | 5.6, FR-CRE-005, FR-CRE-009, ADR-009 | Decide in ADR-009 before Milestone 5; build signing and status on an abstraction until then | Ahmad |
| A5 | Duplicate-account prevention (FR-ID-012) versus no cross-country 1:N biometric search (FR-BIO-005). Unclear whether 1:N biometric de-duplication inside the platform's own traveller vault is allowed | FR-ID-012, FR-BIO-005 | Superseded by SRS v1.2 FR-ID-012 and ADR-022: Hub face deduplication (1:N inside the Hub vault only) plus keyed HMAC of document number for exact matches | Closed by Ahmad (14 December 2026); legal basis open |
| A6 | Data-subject deletion requests versus immutable evidence and append-only audit | FR-AUD-007, 10.2 | Retention restriction and crypto-shredding of personal fields (per-traveller data key) while keeping hash-chained audit metadata | Legal, data controller |
| A7 | Travel Compliance Attestation spanning several jurisdictions: who signs it | FR-MOV-013, FR-MOV-014 | Each source country signs its own segment; the platform presents a bundle and never signs compliance on behalf of a country | Participating countries |
| A8 | Traveller representative / delegation has an actor entry but no functional requirement | 4 | Out of pilot scope; data model leaves room for a `delegation` record | Ahmad |
| A9 | Home/issuing country authority role has no pilot workflow | 4, 7.3 | Modelled only as a federation source in the simulator | Ahmad |
| A10 | Country admin portal technology: SRS lists `Vnti.Admin.Web` without technology; user standard is Blazor for admin; SRS 14.3 puts a workflow designer and policy studio in the country admin portal | 9.2, 9.4, 14.3 | Country admin inside the SvelteKit government portal (reuses AMAN-style xyflow designer); Blazor only for the platform operations console | Ahmad |
| A11 | Public destination catalogue (FR-DST-001) while products are owned by nationally deployed instances | FR-DST-001, 9.5 | Destination nodes publish signed product definitions; the hub serves a read-only public catalogue | Ahmad |
| A12 | Pilot availability target 99.5% (NFR-AVL-001) while multi-region DR is Phase 4 | 13.1, 3.3 | Single-site pilot with tested backup/restore; RPO/RTO to be agreed per pilot country | Ahmad, pilot countries |
| A13 | Basket (FR-APP-015) is P1 in section 6.7 but Phase 4 in section 3.3 | FR-APP-015, 3.3 | Treat as Phase 4; design keeps one payment order per application | Ahmad |
| A14 | Refund rules on rejection, withdrawal or no-decision are not defined | FR-PAY-001, FR-PAY-006 | Country-configured refund policy object with explicit rules; no default refund | Destination authority |
| A15 | Legal-basis catalogue (what legal basis references look like, who maintains them) | FR-FED-003, FR-AUD-006 | Country-maintained reference list, versioned, referenced by agreements and requests | Country administrators |
| A16 | Officer delegation of authority (who may approve or reject, thresholds) beyond RBAC | FR-APP-013, FR-POL-009 | Country-configured decision authority matrix per product, evaluated by the policy engine, enforced by the application service | Destination authority |
| A17 | Time zones for deadlines and stay calculation (destination local legal day) | FR-APP-008, FR-MOV-009 | Store UTC plus the governing time zone per country; deadlines computed in the destination's legal time zone | Ahmad |
| A18 | Kafka (SRS 9.2) versus the user's general "Kafka or Rebus/RabbitMQ" preference | 9.2 | Kafka, consistent with the SRS and with AMAN's actual Kafka usage | Ahmad (confirm) |
| A19 | Synthetic data uses real country names (Saudi Arabia, UAE) in acceptance tests | 16.2 | Use ISO codes SA and AE in synthetic fixtures labelled "synthetic", never implying an agreement exists | Ahmad |

## 3. Technical risks (beyond SRS section 20)

| # | Risk | Impact | Mitigation |
|---|---|---|---|
| R1 | Country isolation designed late or enforced only in queries | Cross-country leakage, programme failure | Isolation in Milestone 0b, before any feature: per-country stores, country context from token, negative tests (AT-004, AT-015) |
| R2 | Workflow runtime scope creep (becoming a general BPM engine) | Schedule | Constrained step catalogue; spike with explicit acceptance before Milestone 2 |
| R3 | Hub/node split adds a protocol from day one | Schedule | Same codebase, two host compositions; run both in one dev environment; protocol versioned from v1 |
| R4 | NHibernate session factory per country store | Not applicable to the chosen design: each node host holds one store, the Hub two (review M5) | Measure the Hub's two factories in M0b |
| R5 | Own token service without MFA or OIDC (ADR-020) deviates from SRS 12.1 and FR-ID-002 | Security, adoption | Second-factor extension point; per-issuer asymmetric keys; written acceptance by pilot countries |
| R6 | IP ownership of AMAN code and `Fluentx` unconfirmed | Legal exposure if copied | No copy before legal confirmation |
| R7 | Credential format decision delayed | Milestone 5 blocked; border verifier integration rework | Decide ADR-009 by end of Milestone 2 |
| R8 | Government agreements and provider procurement dominate the critical path | Pilot date | Simulators for every integration (FR-INT-006); contract-first adapters |
| R9 | Financial OCR quality and authenticity detection are research-grade | P1 scope risk | Keep as separate worker; provider-backed; human review default |
| R10 | Device-bridge access to AMAN is slow and writable by default | Accidental AMAN change | Accepted by Ahmad (folder stays writable); read commands only, no git commands from the bridge |

## SRS v1.2 review (14 December 2026)

Conflicts between the v1.2 decisions and the v1.1 baseline, and how v1.2 handles each:

| # | Item | Conflict | Handling in v1.2 | Still open |
|---|---|---|---|---|
| C1 | Shared multi-country authorisation | SRS 2.3 and 2.4 required a separate application per destination; FR-APP-015 deferred a basket to P1; the research advised against a joint multi-country visa | One submission, one independent application per destination (ADR-021) | Ahmad to confirm that "shared visa" never means one joint decision or fee |
| C2 | Legal effect as a visa | SRS 3.2 excluded replacing visa systems; SRS 19 set the legal effect as pre-clearance only | Effect is whatever each destination's law gives it | Each pilot destination's legal instrument |
| C3 | Hub face deduplication | FR-BIO-005 and 3.2 forbid general 1:N biometric search; FR-BIO-004 keeps templates in approved biometric systems; SRS 20 warns about centralised data; FR-ID-012 is P0 while biometrics are P1, so biometric enrolment moves into the pilot | Recorded as the only exception, Hub-only, dedup-only (ADR-022) | Legal basis, controller, retention, biometric system choice |
| C4 | Native mobile app | No mobile technology in the approved stack | Required deliverable in M6 | Framework choice, driven by chip reading and KYC SDK support |
| C5 | Carrier boarding check "always available" | Each node answers for itself; a Pattern A node outage cannot be hidden by the Hub without holding status data | Documented fallback required (FR-CRE-012) | Fallback policy per destination |
| C6 | Automated grant | FR-APP-013 keeps final authority with the destination | Only the destination enables it, through a published rule; never automated refusal | Per destination legal permission |
| C7 | Credential specifications | SD-JWT VC and Token Status List not yet RFCs | Direction set, confirmation at M5 (ADR-009) | Specification status |
