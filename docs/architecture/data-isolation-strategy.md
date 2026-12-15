# VNTI Data and Country-Isolation Strategy

Document: VNTI Milestone 0
Date: 14 December 2026
Status: Draft for approval
Requirement baseline: SRS 9.5, 9.6, 10.2, 10.3, FR-FED-001 to FR-FED-010, FR-AUD-004 to FR-AUD-008, AT-004, AT-005, AT-015
Related: ADR-002, ADR-003, ADR-015

## 1. Principles

1. Isolation by construction, not by query discipline. A request that resolves to the wrong country must fail because the credentials, connection, keys and topics for another country are not available to it.
2. Defence in depth: application guard, data-access routing, database constraint, encryption key separation, network policy, audit.
3. Same model for Pattern A (dedicated national deployment) and Pattern B (shared platform, logically isolated). Only where the node runs changes.
4. Minimum disclosure: destinations receive a submission package, attestations and minimised assertions; never a query interface into the Traveller Vault or another country.

## 2. Data stores

Since ADR-031 (15 December 2026) there is no central Hub: each member country runs a traveller home service and vault next to its node, and the face deduplication gallery is gone (ADR-030).

| Store | Owner | Contents | Never contains |
|---|---|---|---|
| Home service DB per member country (`vnti_home_sa`, `vnti_home_ae`), ADR-031 | That member country | Its traveller accounts, catalogue copy received from every node, trust registry (member directory), carrier policies, traveller-visible status of its travellers' applications, its audit | Case content, national risk data, other homes' travellers |
| Traveller vault per member country (`vnti_vault_sa`, `vnti_vault_ae`), ADR-031 | That member country (its own nationals, and non-member nationals who last visited it) | Profiles, documents (tokenised numbers), reusable evidence with vetting country and basis, consents, disclosure log | Other countries' nationals who registered elsewhere; biometric templates |
| Node DB per country (`vnti_node_sa`, `vnti_node_ae`) | Destination country | Applications and snapshots, workflow, policy, assessments, screening, financial analysis, payments ledger, authorisations, credentials status, country users and config, country audit; Phase 3 national movement and compliance | Other countries' data; raw vault access |
| Object storage buckets | Same as owning store | Artefacts: document images, uploaded financial documents | Cross-store objects |
| Kafka topics | Same as owning store | Minimised event envelopes with references | Raw biometrics, bank statements (SRS 9.7) |
| Redis | Per host set | Cache keyed `{store}:{country}:{...}`; FusionCache tags prefixed with country | Unprefixed keys |
| OpenSearch (deferred) | Per store, per country index if introduced | Approved searchable fields only | Global index of passenger data (10.2) |

Pattern A: the node's DB, buckets, topics, Redis and keys sit in the country's environment. Pattern B: they sit in the shared cluster but on separate databases, credentials, buckets, topic prefixes and keys.

## 3. Enforcement layers

| Layer | Control | Test |
|---|---|---|
| Identity | Each node's own token service issues its government tokens (RS256, own keys); node API accepts only its own issuer; machine clients use mTLS or `private_key_jwt` | Token from AE node on SA node returns 401 and an audit record |
| Request context | `CountryContext` built once per request from validated claims and server-side membership; immutable; route `{countryCode}` must equal it; no header or query parameter can set it (9.6) | Parameter and header tampering tests (AT-015) |
| Application service | Resource ownership check on every load (`resource.country_code == context.country_code`), purpose and application binding for cross-border requests, classification and field-level disclosure in DTO mapping | Unit and integration tests per service |
| Data access | Node host is configured with one connection string, its own store; the NHibernate session factory is bound to that store. Hub hosts hold vault and hub credentials only | Configuration tests; attempt to resolve another country's session fails at start-up |
| Database | `country_code char(2) NOT NULL CHECK (country_code = '<node country>')` on every country-owned table; separate PostgreSQL role per store with least privilege; append-only tables protected by revoking `UPDATE`/`DELETE` from the application role and by triggers | Migration tests; mis-routed insert fails |
| Encryption | Envelope encryption: data keys per store (and per traveller for vault personal fields to allow crypto-shredding), wrapped by a store KEK in the key manager; signing keys per issuer | Key rotation and revocation runbook test (FR-FED-008) |
| Messaging | Topic prefix per store; Kafka ACLs per service principal; consumers validate `countryCode` in envelope equals their own | Subscription bypass test (AT-015) |
| Cache and search | Key and index prefixes with country; cache wrapper refuses keys without prefix | Cache key test (AT-015) |
| Files | Bucket per store; object keys never contain identifiers like passport numbers; pre-signed URLs short-lived and issued only after an authorisation check | Upload and download tests |
| Network | Kubernetes default-deny network policies; node namespaces cannot reach other node namespaces; only the gateway accepts peer traffic | Policy tests in `test` environment |
| Audit | Every denied cross-country attempt is audited with principal, target, reason | AT-015 asserts audit record |

## 4. Identifiers and protected values

- `traveller_id`: random UUID (version 7 for index locality is acceptable because it contains only time and randomness; it is not derived from personal data). Verified requirement FR-ID-003; choice of UUIDv7 is a recommendation.
- Application number: `(country_code, application_number)` unique; human-readable sequence per country and year, generated in the node.
- Document numbers: encrypted at field level; equality lookup through keyed HMAC with a vault-specific key, used only for authorised exact matching (10.2). No plain or unsalted hashes.
- Cross-store references: opaque identifiers plus signed attestations; no foreign keys across stores (10.3). Nodes reference the traveller by a per-destination pseudonymous subject id issued by the vault, not by `traveller_id`, so VNTI issues no shared identifier. Destinations can still correlate by the document number they legitimately receive for screening and carrier checks; pseudonymous ids do not prevent that (v1.3, review M1).

## 5. Disclosure paths (the only ways data leaves a store)

| Path | From to | Content | Control |
|---|---|---|---|
| Submission package | Vault to node | Fields and assertions required by the product schema version | Traveller consent per application, destination acceptance rules, purpose, signed and hashed |
| Applicant response | Vault to node | RFI answers and new evidence | Bound to application id |
| Status projection | Node to the home service that sent the application | Traveller-visible status, next action, deadlines | Node decides visibility; no sensitive reasons |
| Federation attestation | Node or source country to requesting node | Signed attestation or permitted fields | Agreement, purpose, legal basis, source approval (7.3) |
| Credential verification | Node to verifier | Claims the verifier is entitled to | Verifier authentication and claim policy |
| Carrier boarding check (SRS v1.2) | Node to registered carrier | OK or NOT OK for that destination only | Carrier registry, authentication, audit per query, no profile data |
| Document change notice (v1.3, review H8) | Vault to node | Notice that the travel document bound to an authorisation expired, was cancelled or was replaced, and the new document's required fields | Bound to an existing authorisation id; traveller consent for the new document; signed; node decides re-link (FR-ID-017) |
| Aggregated metrics | Node to home services | Counts only, where the country agreement permits (FR-ADM-005) | Country flag, minimum cell sizes |

No other path exists. In particular there is no database replication (change data capture) between stores or between countries; a node pushes nothing to a home service except the status projection and permitted metrics (ADR-002).

## 6. Retention, correction and deletion

- Retention policy per data category, country and agreement (FR-AUD-004), stored as configuration; a retention worker restricts or purges per policy.
- Evidence corrections create a new version with a supersession link (10.2); nothing is updated in place.
- Deletion requests: vault personal fields are encrypted with a per-traveller data key; erasure where legally permitted destroys that key (crypto-shredding) and keeps non-personal audit metadata. Node copies follow the destination's legal obligations, which may require retention. Requires legal confirmation (`srs-analysis.md` A6).

## 7. Non-production data

Synthetic data only, generated by VNTI seeders (Bogus-style generators) with clearly fictitious names and document numbers in reserved formats. No production data, AMAN data or sanitised real samples in any non-production environment (SRS 12.2, 18.3).

## 8. Open questions for approval
1. Each member country is controller of its own home service and vault under its law (ADR-031); for non-member nationals the visited member country holds the data (A60). Each country still has to confirm this in its agreement.
1. Legal controller entity and hosting jurisdiction of the Hub Traveller Vault (location in the Hub decided 14 December 2026; A1 partly closed).
2. Whether a destination may require a full artefact copy (passport image) in its node or only attestations, per product.
3. Whether aggregated metrics leave nodes at all during the pilot.
4. Key manager for pilot: OpenBao transit (already used by AMAN operations for secrets) versus country HSM from the start.
