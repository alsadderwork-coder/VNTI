# ADR-023: Federation envelope v1 and trust entries

Status: Proposed (M0b-1 spike result, 14 December 2026)
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

ADR-002 requires signed, replay-protected messages between the hub and nodes, each country holding its own root of trust, and the operator only publishing. The baseline review (H3) found that a shared gateway signing for every node would hold every country's key.

## Decision

1. Envelope: a compact JWS (RFC 7515) in JWT form with header `typ` `vnti-fed+jwt`, algorithm RS256 (ES256 accepted). Claims: `iss` sender deployment id (`hub`, `node:SA`), `aud` recipient deployment id, `jti` message id (UUIDv7), `iat`, `nbf`, `exp`, `vnti_ver` (1), `vnti_msg` message type, `vnti_purpose`, `vnti_corr` correlation id, `vnti_payload` JSON payload. Signing over the transmitted bytes avoids JSON canonicalisation.
2. Each hub or node process signs with its own deployment key and verifies inside the receiving process. A gateway never holds a signing key.
3. Lifetime at most 5 minutes, 30 seconds clock skew. The receiver accepts a `(iss, jti)` pair once while it is live (replay cache).
4. Trust entries: a JWS with `typ` `vnti-trust+jwt` describing one deployment (`vnti_deployment`, `vnti_country`, public keys, validity). An entry for `node:XX` is accepted only when signed by the pinned root of country XX; the operator root may sign only the `hub` entry. Roots are pinned per process at onboarding, out of band.
5. Library: Microsoft.IdentityModel.JsonWebTokens, already used by the token service (ADR-020). No new dependency.

## Consequences

Verified by unit tests (tests/Vnti.UnitTests/Federation): tampering, wrong recipient, expiry, excessive lifetime, replay, unknown sender, a key outside the sender's entry, operator substitution of a country entry and cross-country signing are all rejected. Open for M0b-2: mTLS transport, a shared replay store (PostgreSQL) for replicated deployments, agreement and purpose checks, entry revocation and root rotation procedure, and audit of every exchange on both sides.

## Alternatives considered

Detached JSON signature with canonicalisation (JCS, RFC 8785): more code and a canonicalisation dependency for no gain. HTTP Message Signatures (RFC 9421): binds to HTTP, but the envelope must also travel through queues and archives. Signing at a shared gateway: rejected (review H3).
