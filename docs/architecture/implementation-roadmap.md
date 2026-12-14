# VNTI Implementation Roadmap

Document: VNTI Milestone 0
Date: 14 December 2026
Status: Approved baseline (Ahmad, 14 December 2026); M0b split per review M5
Baseline: SRS section 17, adjusted for the hub/node architecture and the AMAN assessment

Durations are not estimated here: team size and government dependencies are unknown (SRS 17 "indicative schedule" caveat). Order, dependencies and exit criteria are the commitment.

## 1. Sequencing logic

What goes first, and why:
1. Country isolation, identity and the hub/node protocol come before any feature. They are the hardest to retrofit and every feature depends on them (risk R1, R3).
2. The workflow runtime is the largest rebuild (AMAN runtime unsuitable) and gates applications, so it is de-risked by a spike before Milestone 2 feature work.
3. Credential format must be decided early (ADR-009) because border verifiers integrate against it and it has long external lead time.
4. External integrations follow stable contracts and simulators; real providers wait for procurement and agreements.

## 2. Milestones

### M0a: Discovery and architecture (this deliverable)
Deliverables: AMAN assessment set, capability matrix, architecture set, ADR-000 to ADR-020, cloud environment plan, this roadmap.
Exit: user approves the baseline and the decisions listed in the executive summary.

### M0b: Foundation and isolation baseline
Split (v1.3, review M5): **M0b-1** solution skeleton, CI, persistence and migrations, CountryContext, two-node isolation tests, audit chain, token service spike, federation envelope spike. **M0b-2** federation transport with mTLS and country-root PKI, machine-to-machine client registry, outbox and inbox with Kafka, observability with PII redaction, local stack with hub and two nodes. Spike (a) is reduced to measuring the Hub's two session factories, because each node host holds one store.
Deliverables (whole of M0b):
- Repository, solution skeleton per `repository-structure.md`, central packages, analyzers, CI pipeline (build, test, architecture tests, secret scan, dependency scan, SBOM).
- Local stack (PostgreSQL, Kafka, Redis, object storage, simulators).
- NHibernate baseline with explicit mappings, migration runner, schema validation test, one store per host.
- `CountryContext`, principal resolution from the deployment's own token service, permission attribute and ABAC guard skeleton, endpoint guard coverage test (adapted from AMAN pattern).
- Hub and two nodes (SA, AE synthetic) running locally; federation envelope v1 signed inside each process, trust entries signed by each country's root (ADR-002), mTLS (dev certificates), replay protection.
- Hash-chained audit, outbox and inbox, Kafka publisher and consumer with idempotency.
- Observability with PII redaction.
- Spikes: (a) the Hub's two session factories (hub and vault), memory and start-up measured; (b) VNTI token service with per-deployment RS256 keys, JWKS and key rotation; (c) workflow runtime prototype (see M2 entry).
Acceptance:
- Solution builds and tests independently of AMAN; architecture tests fail on any `Aman.*`, EF Core, MediatR or MassTransit reference.
- AE officer token against SA node: denied and audited; query-parameter, header, cache-key and topic tampering denied (AT-004 and AT-015 skeleton with a dummy resource).
- A mis-routed insert into a node database fails on the `country_code` check.
- Audit chain verification tool detects a modified row.
Critical path: yes.

### M1: Identity and traveller profile
Deliverables: traveller registration (VNTI token service, email verification, lockout; MFA deferred per ADR-020), profile, names in multiple scripts, documents with protected numbers and artefact upload with scanning, identity verification mock adapter, consent records, profile status, correction requests with before/after history, traveller portal pages (en/ar, RTL).
Acceptance: SRS M1 criteria; AT-001 partially (profile created once); document replacement keeps history (FR-ID-010); duplicate detection by keyed HMAC without auto-merge (FR-ID-012); no node can read the vault (test).

### M2: Catalogue, applications and workflow runtime
Entry gate: workflow spike passes (persisted instances, restart survival, parallel join, timers, wait-for-event, concurrency 409, version pinning).
Deliverables: node catalogue authoring and hub mirror, product schema versions, dynamic forms, evidence requirement and reusability evaluation, submission package protocol, case lifecycle with transition table, RFI with deadlines, timeline, officer queues and case view, VNTI workflow engine (definition model adapted from AMAN), designer v1 in government portal.
Acceptance: AT-001, AT-002 (without payment), AT-005, AT-009; two countries publish different products and requirements; snapshots immutable.
Decision due by end of M2: ADR-009 credential format and whether each issuing node runs the OpenID4VCI/HAIP authorisation server (review Q5).

### M3: Fees and payments
Deliverables: fee schedules, payment orders from server-side configuration, payment simulator, webhook processing with durable idempotency, ledger, refunds, reconciliation foundation, country finance configuration, separate platform-fee accounting (FR-PAY-008).
Acceptance: AT-002, AT-003; duplicate callbacks do not duplicate payment; client cannot alter amount or merchant; browser redirect alone never confirms payment.

### M4: Policy studio and officer assessment
Deliverables: policy versions with effective dating and dual-control publication, per-dimension rules and findings, explanations, missing-input semantics, simulation with synthetic cases, manual tasks, escalation, decisions, reconsideration, override with mandatory reason.
Acceptance: AT-006, AT-007, AT-014; no aggregate cross-dimension score exists in schema or API.

### M5: Credential and federation
Deliverables: credential schema per ADR-009, signing with per-issuer keys, status and revocation with dual control, verification API, offline status artefact, federation agreements, purpose-bound attestation request and response, two-country federation simulator.
Acceptance: AT-005 (via federation), AT-010; no unrestricted cross-country search exists (negative tests).

### M6: Verification integrations (contracts and simulators first)
Deliverables: provider-neutral adapters for KYC, biometrics, screening, financial OCR pipeline (worker), outage and retry handling, provider selection by country policy.
Acceptance: AT-007, AT-008; provider types absent from domain (architecture test); "unavailable" never maps to "clear".

### M7: API/PNR, movement and compliance
Deliverables: API, PNR, airline event and border movement schemas and ingestion, idempotent ingestion, reconciliation, stay calculation, findings, attestations with coverage.
Acceptance: AT-011, AT-012, AT-013.

### M8: Pilot hardening and country onboarding
Deliverables per SRS M8 plus: threat model per SRS 12.4, penetration test remediation, load tests against SRS 13.2 targets, backup and restore drills, onboarding runbook, officer training material, production manifests for the chosen deployment pattern per pilot country.
Acceptance per SRS M8.

## 3. Dependency graph (critical path in bold)

```text
**M0a -> M0b** -> M1 -> **M2 (workflow runtime)** -> M3 -> M4 -> **M5 (credential, federation)** -> M8
                         M2 -> M6 (contracts can start after M2 interfaces stabilise)
                         M5 -> M7
External, parallel from M0a: legal (vault controller, data sharing, dedup gallery basis), written acceptance of the MFA deviation,
provider procurement, country agreements, credential format agreement with border verifiers.
```

## 4. Approval state

Ahmad approved the baseline and the start of M0b on 14 December 2026. Work beyond M0b needs his approval. No AMAN code is copied without a reuse-register entry (ADR-000).

## SRS v1.2 impact (14 December 2026)

- M1 adds: one-profile rule with the deduplication adapter (mock gallery, synthetic faces only), per-destination subject ids, passport binding.
- M2 adds: multi-destination submission (one application per node), dynamic fee lines and expedited tier in the quote snapshot.
- M5 adds: verifier registry, credential profile per ADR-009, annulment and re-link states, carrier boarding check with simulator.
- M6 adds: native mobile app (chip reading, provider SDK capture, app attestation, wallet), CSCA trust store with synthetic test certificates, Passive Authentication activity, injection-detection outcome recording, provider processing locations, in-node screening, SLTD adapter (mock), re-screening trigger, automated grant activity, disclosure log.
- The native mobile app is a new deliverable with its own stack decision (not yet made; see the open items in the v1.2 report).
