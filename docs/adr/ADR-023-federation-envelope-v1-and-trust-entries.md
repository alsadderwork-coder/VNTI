# ADR-023: Federation envelope v1 and trust entries

Status: Proposed (M0b-1 spike result, 14 December 2026; implemented in the P0 pilot)
Amended by: ADR-047 (a message from another country also needs that country's grant)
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

## Implementation notes (P0 pilot)

- Message id: the relay uses `{sender deployment}-{outbox id}` as `jti`, so every retry of one outbox row carries the same id. A retry is signed again with a fresh `iat` and `exp`. This replaces the UUIDv7 `jti` of point 1.
- Replay protection for `/federation/v1/messages` is the durable inbox of ADR-025 (`inbox_message`, keyed by sender and message id, written with the handler's transaction) instead of the in-memory cache of point 3. The lifetime check of point 3 still applies.
- Trust bundle: each process loads its roots and signed entries from a trust bundle file at start (`Federation:TrustBundlePath`). The local stack generates one with `Vnti.DevSetup`.
- Purpose and sender checks per handler are done (ADR-025 point 4).
- Done in M8 (14 December 2026): an older trust entry never replaces a newer one (key rotation with an overlap entry); signed revocations (`vnti-trust-revocation+jwt`, by the same authority that may sign the entry) withdraw key ids for good; the bundle carries revocations and hosts reload it when the file changes; `Federation:PinnedRootsPath` lets each deployment pin roots it accepted out of band so the bundle publisher cannot substitute one; optional mTLS (`Federation:Mtls`) with the client certificate's CN bound to the sending deployment; `Vnti.TrustTool` signs entries and revocations offline. Replay protection is the durable inbox. Root rotation stays a manual, out-of-band re-pinning (runbook step 10).
- Attestations for relayed answers (FR-FED-005): an answer that passes through the hub is signed end to end by the source node as a separate JWS (`typ` `vnti-attestation+jwt`, audience the requesting node, `jti` the request id, one-year lifetime) with the same federation key as its envelopes. The receiver checks it against the trust registry entry of the source node. The different `typ` keeps an attestation from being accepted as an envelope and the other way round. The hub can read an attestation (signed, not encrypted); encrypting it to the requesting node (JWE) is open for M8.

## Alternatives considered

Detached JSON signature with canonicalisation (JCS, RFC 8785): more code and a canonicalisation dependency for no gain. HTTP Message Signatures (RFC 9421): binds to HTTP, but the envelope must also travel through queues and archives. Signing at a shared gateway: rejected (review H3).
