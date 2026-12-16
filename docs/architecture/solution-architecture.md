# VNTI Solution Architecture

Document: VNTI Milestone 0
Date: 14 December 2026
Status: Draft for approval
Inputs: SRS v1.3 draft (consistency pass of 14 December 2026), `docs/requirements/srs-analysis.md`, `docs/aman-reference/*`

Labels used: Recommendation (proposed design), Assumption (needs confirmation), Verified (checked against a source).

## 1. Architecture summary

One codebase, a modular monolith, composed into two kinds of deployable host sets:

- Platform Hub: traveller-facing services that are not owned by any destination: traveller accounts, profile and Traveller Vault (reusable evidence), public destination catalogue (read-only mirror), trust registry, federation routing, traveller notifications, platform operations.
- National Node (one per participating country): everything a destination owns: application cases, submission snapshots, workflow, policy and assessment, officer work, decisions, authorisations and credential issuance, payments and settlement for that country's fees, country administration, country audit, national movement data and compliance.

Hub and nodes talk only through the federation protocol (HTTPS, mTLS, signed and replay-protected messages). Each hub and node process signs and verifies its own messages with its own keys; a gateway is only per-deployment ingress, mTLS termination and routing, and never holds another deployment's signing key (v1.3, review H3). The same protocol is used whether a node runs in the shared platform cluster (Pattern B) or in the country's own environment (Pattern A). The deployment pattern therefore becomes configuration, not code (FR-FED-009, SRS 9.5).

Recommendation, requires approval (ADR-002, ADR-015). The simpler alternative, a single shared deployment holding every country's database credentials, was rejected because it makes Pattern A a later rewrite and puts every country's credentials in one process.

```text
                         Travellers (browser, native app)   
                                     |
                         +-----------v------------+
                         |  Traveller Portal (SK) |
                         +-----------+------------+
                                     | Hub token service, BFF cookie     
+------------------------------------v-----------------------------------------+
| PLATFORM HUB                                                                  |
|  Hub API host            Hub Workers           Gateway (hub ingress)          |
|  - Identity & profile    - outbox relay        - mTLS termination, routing    |
|  - Traveller Vault       - notifications       - no signing keys              |
|  - Catalogue (mirror)    - verification jobs   - trust registry               |
|  - Consent               - status projection                                  |
|  Stores: hub DB, vault DB, object storage (vault), Kafka (hub), Redis (hub)   |
+------------------------------------+-----------------------------------------+
                                     | mTLS + signed envelopes (v1 protocol)
          +--------------------------+---------------------------+
          |                                                      |
+---------v-----------------------------+       +----------------v--------------+
| NATIONAL NODE  SA                     |       | NATIONAL NODE  AE             |
|  Node API host (officer, admin,       |       |  (same image, own config,     |
|   payments webhooks, verification)    |       |   own credentials, own keys)  |
|  Node Workers (workflow timers,       |       |                               |
|   adapters, outbox, movement)         |       |                               |
|  Gateway (node ingress, no keys)      |       |                               |
|  Stores: SA DB, SA object storage,    |       |                               |
|   SA Kafka topics, SA Redis, SA keys  |       |                               |
+---------------------------------------+       +-------------------------------+
          ^                                                      ^
  Government Portal (SK), SA node issuer                Government Portal, AE node issuer
  Border verifiers (credential verify API)               Border verifiers
```

## 2. Host composition

> Current hosts (ADR-031, ADR-044, 16 December 2026): there is no hub. Each country runs a home service and a node,
> each as `Vnti.Api.Main` (people) plus `Vnti.Api.Integration` (federation, relay, webhooks, callbacks, feeds), and one
> `Vnti.Business.<Country>` gRPC host for its outside systems. The table below is the original M0 proposal.

| Host | Composition | Scaling and isolation reason |
|---|---|---|
| `Vnti.Hub.Api` | Identity and Profile, Traveller Vault, Catalogue (read), Consent, Notification (traveller), Platform Ops API | Public traveller traffic |
| `Vnti.Hub.Workers` | Outbox relay, notification dispatch, identity verification adapters (mock first), catalogue sync, status projection | Background and provider I/O |
| `Vnti.Node.Api` | Applications (officer side), Workflow, Policy and Assessment, Decisions, Authorisations and Credential issuance and verification, Payments, Country Administration, Movement and Compliance query | Country-owned; one deployment per country |
| `Vnti.Node.Workers` | Workflow timers and resumption, provider adapters (screening, KYC, financial), payment reconciliation, movement ingestion and reconciliation, outbox relay | Long-running and provider I/O |
| `Vnti.Federation.Gateway` | Per-deployment ingress for peer traffic: mTLS termination and routing only. Envelope signing, verification, replay checks, agreement and purpose checks and audit run inside each hub or node process with that deployment's own keys (v1.3, review H3) | One per deployment, never shared across countries |
| `traveller-portal` (SvelteKit) | Traveller web UI | |
| `traveller-app` (native Android and iOS, SRS v1.2) | Traveller mobile app: chip reading, provider SDK capture with app attestation, standards-based wallet (OpenID4VCI, OpenID4VP) | Calls Hub API for profile and applications; credentials are issued by the destination node directly to the wallet, and the Hub keeps only a reference and status projection (v1.3, review M3) |
| Carrier check endpoint (in `Vnti.Node.Api`, exposed through that node's own ingress) | OK or NOT OK per destination for registered carriers (FR-CRE-012) | Availability target and fallback set per destination; where a board or no-board system exists, status is published into it (assumed answer to review Q7); no Hub dependency |
| `government-portal` (SvelteKit) | Officer workspace and country administration, including workflow designer and policy studio | Reuses AMAN-style design system and xyflow designer |
| `ops-console` (Blazor Server) | Platform operations: instance health, onboarding status, key and trust status, platform audit, aggregated metrics | User standard: Blazor for admin |

All .NET hosts are built from the same solution. A host registers only the modules it composes; architecture tests check that, for example, `Vnti.Hub.Api` does not register the Applications case repository.

## 3. Module map

Full responsibilities, owned data and dependency rules are in `module-boundaries.md`. Placement:

| Module (SRS 9.3) | Runs in |
|---|---|
| Identity & Access (traveller accounts, principals, grants) | Hub (traveller accounts, hub token service), Node (government accounts, node token service) |
| Traveller Profile, Identity Verification, Evidence & Document Management | Hub (Traveller Vault) |
| Biometric Assurance, KYC Hub | Hub for profile-level verification; Node when a destination requires its own check |
| Security & Intelligence, Financial Document Intelligence | Node |
| Destination Catalogue | Node (authoring) and Hub (published mirror) |
| Application Management | Hub (traveller draft and submission UI flow), Node (case) |
| Payment & Settlement | Node |
| Workflow Engine, Policy Studio / Assessment Engine | Node |
| Credential & Authorisation | Node (issuer, status), Hub (wallet index) |
| Federated Exchange Gateway | Gateway host |
| Movement Intelligence, API/PNR Integration, Immigration Compliance | Node (Phase 3) |
| Notification Service | Hub (traveller channels), Node (officer notifications) |
| Audit & Governance | Every host, separate chain per store |
| Country Administration | Node |
| Platform Operations and Reporting | Hub, ops console |

## 4. Application submission flow (cross-boundary)

0. (SRS v1.2) A traveller may select several destinations in one submission. The Hub creates one draft per destination and runs steps 1 to 9 independently for each (ADR-021); nothing below is shared between them except the profile.
1. Traveller drafts an application in the Hub against the destination's published product version (schema, required evidence, fee quote from the node's published fee schedule).
2. Hub evaluates evidence reusability against the product's acceptance rules (valid, in purpose, consented, accepted by destination) and lists gaps (FR-APP-005, FR-APP-006).
3. On submit, the Hub builds a Submission Package: only the fields and evidence assertions the destination schema requires, with consent references and evidence hashes; artefacts (for example passport image) are included only if the product requires the artefact, re-encrypted for the destination.
4. Hub signs the package and sends it through the destination's ingress to the destination node (`Application.SubmissionPackage.v1`, idempotency key = hub draft id + version).
5. Node creates the `DestinationApplication`, immutable snapshot, binds workflow version and policy version, returns application number.
6. Payment order is created by the node from server-side fee configuration; checkout uses the destination's provider; provider webhooks terminate at the node (FR-PAY-003, FR-PAY-004).
7. Node publishes traveller-visible status events back to the Hub (status projection, next required action, RFI with deadline). Sensitive reasons stay in the node (FR-NOT-003, FR-SEC-007).
8. RFI responses travel Hub to node as `Application.ApplicantResponse.v1` linked to the same application (FR-APP-009).
9. On approval the node issues the authorisation and signed credential directly to the traveller's wallet; the Hub stores only the credential reference and status projection, never the payload (v1.3, review M3). The pilot credential holder until the native app ships (FR-CRE-001 P0 versus FR-CRE-008 P1) is open.

## 5. Data and isolation

Summary (details in `data-isolation-strategy.md`):
- One PostgreSQL database per national node; one hub database; one Traveller Vault database. Each has its own database role and credentials, mounted only into the hosts that need them.
- Every country-owned table has `country_code` with a `CHECK` constraint pinned to the node's country, so a mis-routed write fails in the database.
- Country context comes from the token issuer (the node's own token service, bound to one country) and membership grant, resolved once per request into an immutable `CountryContext`; a node host refuses any principal whose country differs from its own.
- Keys: per-store envelope encryption with country-separable key encryption keys (FR-FED-008), signing keys per issuer.

## 6. Authentication and authorisation

Recommendation (ADR-020, ADR-003):
- Identity: a VNTI token service adapted from AMAN's login mechanism (ADR-020), one issuer per deployment (hub and each node). Account populations: travellers (self-registration, email verification), officers and country admins per node, platform staff on the hub. MFA and national IdP federation are deferred (recorded SRS deviation). Tokens are signed with one RS256 key per deployment, published as JWKS. Peer gateways use mTLS client certificates.
- Browser apps use a backend-for-frontend: the BFF signs in against its deployment's token service and holds tokens server-side; HttpOnly, Secure, SameSite cookie to the browser, CSRF protection on state-changing calls (SRS 12.3). Access tokens short-lived; refresh rotation by the token service.
- APIs validate JWTs with the deployment's own RS256 keys (JWKS). Node API accepts tokens only from its own issuer. The hub reaches a node only through signed federation envelopes, never with a token.
- Machine clients (carriers, border verifiers, provider callbacks, government sources) authenticate with mTLS client certificates or `private_key_jwt` against a per-deployment client registry (ADR-020 item 6; v1.3, review H2). Interoperable wallet issuance (OpenID4VCI with HAIP) needs an OAuth authorisation server per issuing node; assumed in scope as its own M5 work item (assumed answer to review Q5, decision by end of M2).
- Authorisation layers: (1) endpoint capability permission (RBAC), (2) application-service guard for resource ownership, application binding, purpose and classification (ABAC), (3) data layer bound to the node's own store. Field-level disclosure applied when building DTOs for officers and in federation responses.
- Platform roles have no permissions on node case endpoints, and the ops console has no node database credentials (FR-FED-010).

## 7. Workflow and risk-assessment integration

Recommendation (ADR-007, ADR-008, ADR-018, ADR-019):
- VNTI Workflow module inside the node: typed declarative definitions (AMAN-informed), PostgreSQL-persisted instances with optimistic concurrency, multi-token execution for parallel branches, human tasks with queues and SLAs, timers, wait-for-event, and a policy-evaluation step.
- Workflow never calls external systems inline. A step emits a command to the outbox; an adapter worker executes it idempotently and publishes a result event; the engine resumes on that event. Provider failure leaves the step in `awaiting_external_check` with retries and visible status, never "clear" (NFR-AVL-003, FR-SEC-008).
- Policy and Assessment module evaluates the application's facts against the pinned `DestinationPolicyVersion` and produces per-dimension findings with explanations; the workflow branches on findings, and only authorised roles record decisions. No cross-dimension aggregate score exists in the data model.
- The application service, not the workflow engine, owns state transitions of `DestinationApplication`; the engine calls application-service operations so permission checks, audit and invariants apply uniformly.

## 8. External provider and government integration boundaries

| Boundary | Pattern | Rules |
|---|---|---|
| Provider adapters (KYC, biometric, document verification, screening, financial, payment, notification) | `Vnti.Integrations.Contracts` VNTI-owned interfaces; one adapter project folder per provider; simulator adapter for each category | No vendor types cross the contract (FR-INT-001); adapter declares operations, data categories, country availability, auth method, timeout, retry, retention (FR-INT-003); country-scoped secret references only; outbound allowlist per adapter |
| Inbound webhooks (payments, KYC callbacks) | Node webhook endpoint per provider code | Signature verification, timestamp window, durable idempotency table keyed by provider event id, schema version (FR-INT-005, FR-PAY-005) |
| Government sources (border movement, national watchlists, national KYC) | Node-side adapters with mTLS, behind the node; in Pattern A they never leave the country environment | Source authentication and authorisation per country and data type (11.7) |
| Cross-country exchange | Federation protocol only (signed in the sending process) | Purpose-bound requests, source approval, signed attestations, nonce and expiry, full audit on both sides (7.3, FR-FED-003 to 006) |
| Border verifiers | Node credential verification API | Returns only claims the verifier is authorised to see (11.6) |

No real government endpoint, credential or legal permission is configured until supplied and approved (SRS 18.1 rule 9).

## 9. Messaging

- Kafka per environment, with topic prefixes per store owner: `vnti.hub.*`, `vnti.{cc}.*` (cc = ISO 3166-1 alpha-2, lower case). In shared deployments, Kafka ACLs restrict each node's principal to its own prefix. Assumption: Kafka ACL management on the bare-metal cluster is available; confirm during Milestone 0b.
- Envelope as SRS 9.7 plus `signature` when crossing the gateway. Publish through a transactional outbox table; consumers record processed `eventId` in an inbox table for idempotency.
- Client: Confluent.Kafka (Apache-2.0; NuGet latest stable 2.16.0 when checked on 14 December 2026) wrapped in a thin VNTI publisher and consumer. No MassTransit (v9 is a commercial release) and no MediatR.
- No events cross countries over Kafka; cross-country traffic goes through the gateway.

## 10. Deployment and environment separation

| Environment | Purpose | Data | Integrations |
|---|---|---|---|
| `local` | Developer machine or Claude Code cloud container | Synthetic | Simulators only |
| `dev` | Shared integration on bare-metal Kubernetes, VNTI namespaces only | Synthetic | Simulators only |
| `test` | Automated E2E, isolation and security tests, performance baselines | Synthetic | Simulators; provider sandboxes once contracts exist |
| `pilot-staging` | Country acceptance rehearsal | Synthetic or approved test identities | Provider sandboxes, government test endpoints under agreement |
| `pilot` | Production pilot | Real data only after legal, security and residency approvals (SRS 18.3 item 10) | Approved production integrations |

Kubernetes: namespaces per host set and per country node (`vnti-hub`, `vnti-node-sa`, `vnti-node-ae`), each with its own ingress for peer traffic, default-deny network policies, ExternalSecrets from OpenBao (as AMAN does) with per-namespace policies, Helm chart per host type with values per country, Helmfile per environment, Azure DevOps pipelines with environment approvals after the move to Azure (GitHub Actions until then). Separate clusters or at least separate namespaces and node pools between non-production and pilot.

## 11. Cross-cutting

- Observability: OpenTelemetry traces across API, workflow, Kafka and adapters; Serilog structured logs with a redaction enricher and a denylist of PII fields; metrics labelled by country where permitted (13.4).
- Audit: append-only, hash-chained audit per store (`audit_event` with `prev_hash`, `hash`), periodic anchor of chain heads into the hub's platform audit; actor, role, country, action, target, reason, purpose, correlation id, outcome (FR-AUD-003).
- Files: S3-compatible object storage with a bucket per store, server-side envelope encryption with the store's key, malware scanning before acceptance, size/type limits (12.3).
- Localisation: English and Arabic with RTL at pilot (13.5), keys never localised text.

## 12. What is intentionally not decided here

- Credential format and status mechanism (ADR-009, decision by end of Milestone 2).
- OpenSearch use: deferred until a measured search need exists; pilot queues and catalogue use PostgreSQL (SRS "only for approved searchable data").
- Biometric provider and on-premise biometric storage: Phase 2.
- Production key management (HSM per country): Phase 4; pilot uses OpenBao transit or equivalent, to be confirmed in Milestone 0b.

## 13. SRS v1.2 additions (14 December 2026)

| Capability | Where | Kind |
|---|---|---|
| Multi-destination submission (FR-APP-015) | Hub fans out, one application per node | Platform flow, ADR-021 |
| One profile per person, Hub face deduplication (FR-ID-012) | Hub, approved biometric system behind an adapter | Platform, ADR-022 |
| Per-destination subject identifiers (FR-ID-018) | Hub vault mapping | Data model, ADR-004 |
| ePassport chip verification (FR-ID-015) | Capture in native app; Passive Authentication as a node business activity, also run in the Hub at profile level | Business activity |
| CSCA trust store (FR-ID-016) | Trust registry in the Hub, published to nodes | Platform |
| Verifier registry (FR-CRE-011) | Trust registry; each country registers its verifiers | Platform |
| Carrier boarding check (FR-CRE-012) | Node answers through its own ingress | Platform API |
| Passport binding and re-link, annulment (FR-ID-017, FR-CRE-006) | Node authorisation lifecycle | Data model |
| Injection and deepfake detection (FR-BIO-008) | KYC or biometric provider; VNTI records the outcome | Provider obligation |
| Provider processing location (FR-KYC-007) | Provider registry | Platform |
| Sanctions screening, SLTD via NCB, automated grant, re-screening (FR-SEC-009 to 011, FR-APP-016) | Node | Business activities called from workflows (SRS 8.4) |
| Disclosure log (FR-AUD-011) | Hub, fed by audit events from nodes and Gateway | Cross-cutting |
| Credential profile (FR-CRE-008) | Node issues to the wallet directly; Hub keeps a reference index | ADR-009 |
| Dynamic fee lines and expedited tier (FR-PAY-001, 013, 014) | Node fee schedule | Data model, ADR-006 |
