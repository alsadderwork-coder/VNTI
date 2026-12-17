# VNTI threat model

Version 1, 14 December 2026. Scope: the code in this repository (hub, vault, national nodes, portals, operations console, federation, wallet issuance and presentation) as deployed by `Platform/Cloud/Vnti.K8s/Helm`. Method: data flows, then STRIDE per trust boundary, then the controls in the code and the residual risks. Each control names where it lives so a reviewer can check it. This is a design-level model; it has not had an independent review or a penetration test.

## Assets

| Asset | Where | Why it matters |
| --- | --- | --- |
| Traveller profile, documents, face references, financial evidence | Vault (hub site) | Personal and sensitive data; one breach exposes travellers of every destination. |
| Destination cases, decisions, authorisations | Each country's node | Sovereign data; decisions have legal effect. |
| Root keys (operator, each country) | Offline, custodians | Decide which deployment keys are trusted. |
| Deployment keys: token, federation, credential | Each deployment's secret | Forged tokens, messages or credentials. |
| Field encryption and lookup keys | Each deployment's secret | Read every protected field. |
| Audit chains | Every store | Accountability and evidence. |
| Wallet credentials (SD-JWT VC) | Traveller's wallet | Proof of authorisation at boarding and at the border. |

## Trust boundaries

1. Internet to portals and public endpoints (traveller portal, government portals, node wallet and verifier endpoints, status list).
2. Portal server (BFF) to API: tokens live in HttpOnly cookies on the portal server; the browser never holds them.
3. Hub to node and node to hub: federation over HTTPS with signed envelopes.
4. Deployment to providers (KYC, screening, SLTD, payments, notifications): adapters declared per deployment (FR-INT-003).
5. Verifiers and carriers to a node: private_key_jwt client credentials.
6. Wallet to node: OpenID4VCI issuance, OpenID4VP presentation, status list.
7. Operators and administrators to clusters, databases and key material.

## STRIDE by boundary

| # | Threat | Controls in place | Residual risk and follow-up |
| --- | --- | --- | --- |
| S1 | Spoofed traveller or officer sign-in | PBKDF2 passwords, lockout after repeated failures (`SvcAccountAuth`), per-client sign-in rate limit (`SignInRateLimit`, client address forwarded by the BFF and trusted only from `ForwardedHeaders:TrustedNetworks`), refresh token rotation, email verification for travellers | No MFA: deferred by decision (ADR-020, SRS 1.3). Officers and administrators are the main exposure; MFA or national IdP sign-in should come before production. |
| S2 | Spoofed peer deployment in federation | Every envelope signed by the sender's federation key; key accepted only from a trust entry signed by the sender's own root (`TrustRegistry`); roots pinned per deployment (`Federation:PinnedRootsPath`); optional mTLS with CN bound to the sender (`FederationMtls`) | Pilot pins roots from the bundle. Production must use pinned roots files (runbook step 1). |
| S2a | Stolen credential of a member country or outside system (ADR-047) | Client secret and a TOTP code that works once, both checked with the client row locked; calls accepted only from listed networks; a country's credential is useless without its federation signing key; stored encrypted at the receiving country, hashed (secret) or encrypted (TOTP key) at the granting one; shown once; suspension works at once | No automatic expiry or rotation reminder. The two parts must travel by two routes (O22). Behind a proxy the address check needs `ForwardedHeaders:TrustedNetworks`. |
| S3 | Spoofed verifier | RFC 7523 client assertion signed by a registered key, audience = token endpoint, lifetime at most 5 minutes, single-use jti stored in the node database (`AssertionReplayGuard`) | Verifier keys are registered by the country administrator; no key expiry or rotation workflow for verifier keys yet. |
| S4 | Forged wallet presentation | Issuer signature against the node's credential keys, Key Binding JWT with holder key from `cnf`, audience = OpenID4VP client id, request nonce, `iat` window, `sd_hash` (`CredentialVerifier`); single-use state (`SvcPresentations`) | Issuer keys are RS256, not ES256 as HAIP expects; no wallet attestation, so any conformant wallet holding the key is accepted (ADR-026). |
| S5 | Spoofed payment webhook | HMAC signature over timestamp and body with a per-node secret, fixed-time comparison (`SvcPayments`) | Secret rotation is manual. |
| T1 | Tampering with stored cases or audit | Append-only tables enforced by triggers (`vnti_reject_modification`), hash-chained audit with verification endpoints, optimistic concurrency on mutable rows | A database superuser can still rewrite history; ship audit heads to an external store per site (not built). |
| T2 | Tampering with messages in transit | Signed envelopes, idempotent inbox, replay cache bounded by envelope lifetime | None beyond S2. |
| T3 | Rollback to an old trust entry or reuse of a compromised key | An older entry never replaces a newer one; signed revocations remove key ids permanently (`TrustRegistry`) | Revocation distribution depends on the bundle reaching each deployment; hosts reload every minute. |
| R1 | Officer denies a decision or a disclosure | Every decision, override, refund, verifier check and presentation is audited with actor, purpose and reason; traveller disclosure log (FR-AUD-011) | Withheld entries (A15) are invisible to the traveller by design; the legal basis is recorded. |
| I1 | Cross-country access to cases | One database per country with `country_code` CHECK constraints, node issuer and audience per country, country claim checked on every request (`UseNodeCountryContext`), integration tests for denial and audit (`CountryBoundaryTests`) | Hub operators can see platform metadata, not case content. |
| I2 | Over-disclosure to verifiers and carriers | Claim sets per verifier; carriers get status and validity only; selective disclosure in the wallet credential; DCQL asks only for the claim set's claims and the node drops anything else (`SvcPresentations.ClaimsFor`) | Claim sets are fixed in code (carrier, border); new sets need a release. |
| I3 | Database or backup theft | AES-256-GCM field encryption with keys outside the database, HMAC lookups, backups optionally age-encrypted and checksummed | Metadata (dates, statuses, product codes) is not encrypted. Key custody and rotation procedures are per site. |
| I4 | XSS in portals stealing sessions | Tokens are HttpOnly cookies on the portal server; CSP restricts scripts to the portal's origin with nonces, no framing (`vite.config.ts`); Svelte escapes output by default | Styles and form targets are not restricted by CSP (payment redirect). |
| I5 | Raw biometrics or financial documents reaching destinations | Destinations receive findings and summaries, not raw templates or documents (CLAUDE.md section 4, FR-FIN); face dedup runs in the hub (ADR-022) | Dedup legal basis is still open (assumptions list). |
| D1 | Sign-in or token endpoint flooding | Per-client fixed-window rate limit; account lockout | Per-IP limits are weak against distributed attacks; put the ingress or a WAF in front with its own limits. |
| D2 | Node outage blocks boarding | Carrier fallback policy published to the hub and served while the node is down (FR-CRE-012); signed status list usable offline until it expires (FR-CRE-009) | Fallback decisions by carriers are outside VNTI's control. |
| D3 | Replicas double-running jobs | Advisory-lock lease per job pass (`JobLease`), outbox `FOR UPDATE SKIP LOCKED` | None known. |
| E1 | Officer escalates to supervisor or administrator actions | Permission checks per endpoint (`RequirePermission`), roles per country, invitations by country administrators, second-person approval for CSCA imports | No separation-of-duties rule for decision plus override by the same person beyond what roles allow. |
| E1a | A member country sends more than it was allowed to (ADR-047) | Every message from another country is checked against the stored grant: status, address and the permission of its type; types without a permission are refused; a grant or its widening is approved by somebody other than its last editor; refusals audited | With `Federation:RequireCountryGrants=false` (upgrade only) the signature alone decides. |
| E2 | Container escape or lateral movement in the cluster | Non-root, read-only root filesystem, all capabilities dropped, seccomp RuntimeDefault, no service account token, NetworkPolicy on ingress | Egress is open; restrict at the site firewall. |
| E3 | Supply chain | Central package management with pinned versions; a known-vulnerable transitive package was pinned to a fixed version | CI audits NuGet and npm packages, writes CycloneDX SBOMs of the backend and web apps and scans them with Grype (fails on fixable high or critical findings). No container image SBOM or image signing yet. |

## Out of scope for this release

- The Android traveller app (ADR-027) needs its own model: device compromise, screenshots of QR codes, cloned chips (no Chip or Active Authentication yet), and the local-only settings (cleartext HTTP, software keys accepted). Key extraction is reduced by Keystore keys with attestation checked by the Hub.
- Real provider integrations: simulators only. Each adapter declaration lists data categories and locations to review per provider contract.
- Physical and personnel security of sites and custodians.

## Follow-up list (ordered)

1. MFA or national IdP for officers and administrators.
2. Pinned roots files and mTLS (or mesh mTLS) in every production deployment.
3. External anchoring of audit chain heads.
4. HAIP items done in the mobile round (ADR-027); remaining: Chip Authentication or Active Authentication, attestation challenge endpoint, a separate verifier certificate.
5. Container image SBOM and image signing in CI (package SBOMs and dependency scanning are in place).
6. WAF or ingress rate limits; egress allow-lists per deployment.
7. Verifier key expiry and rotation workflow.
