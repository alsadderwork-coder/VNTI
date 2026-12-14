# ADR-020: Authentication and authorisation reuse/adaptation decision

Status: Accepted by Ahmad (14 December 2026); baseline approval pending
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 9.2 and 12.1 require OIDC/OAuth 2.1, MFA for all users, stronger officer assurance, national IdP federation and service identities. FR-ID-001 requires traveller self-registration; FR-ID-002 requires MFA. AMAN's login is a custom token issuer built for staff accounts bound to port, shift, NFC and desk; its gaps against the VNTI requirements are recorded in the AMAN assessment, kept outside this public repository.

## Decision (settled by Ahmad, 14 December 2026)

1. VNTI adapts AMAN's login mechanism into a VNTI token service. No Keycloak and no OpenIddict (no new technology).
2. Kept from AMAN as patterns: password hashing, refresh rotation, HttpOnly cookie transport, permission attribute and cached grants, endpoint authorisation coverage test.
3. Removed for VNTI: port, shift, NFC, desk and iShield concepts. Added: traveller self-registration and email verification, country tenancy and ABAC (ADR-003), login lockout and rate limiting.
4. MFA is deferred. This is a recorded deviation from SRS 12.1 and FR-ID-002 (and from 9.2 for OIDC and national IdP federation). The token service keeps an extension point for a second factor so MFA can be added without changing token or session formats.

5. Token signing (chosen 14 December 2026): one RS256 key pair per deployment issuer (the hub and each National Node), public keys published as JWKS with RFC 7638 key ids. A node accepts its own tokens only; cross-deployment calls go through the Federation Gateway with mTLS and signed envelopes, never with another deployment's user token. Private keys are held per deployment (key manager or HSM per ADR-015). AMAN's token signing scheme is not used.

6. Machine clients (v1.3, review H2): carriers, border verifiers, provider callbacks and government sources are registered per deployment in a client registry and authenticate with mTLS client certificates or `private_key_jwt` (RFC 7523) signed with a key registered for that client. No shared secrets. Hub to node traffic uses signed federation envelopes, not client tokens.
7. Wallet issuance (assumed answer to review Q5): if ADR-009 keeps OpenID4VCI with HAIP, each issuing node needs an OAuth authorisation server with PKCE (S256), DPoP, wallet attestation and PAR. This is sized as its own Milestone 5 work item inside the VNTI token service; the fallback is issuance only to the VNTI app. Decided by end of Milestone 2.

## Consequences

VNTI builds and maintains its own token service, recovery and registration flows. Until MFA lands, officer and admin accounts rely on password, lockout and network controls; pilot countries must accept this deviation in writing before go-live. National IdP federation is not available in the pilot.

## Alternatives considered

Keycloak (26.x) and OpenIddict (Apache-2.0): rejected by Ahmad as new to the stack. Reuse AMAN SvcAuth unchanged: rejected because of the staff and port coupling.
