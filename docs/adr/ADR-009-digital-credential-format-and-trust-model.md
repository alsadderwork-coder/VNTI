# ADR-009: Digital credential format and trust model

Status: Direction set by SRS v1.2 (14 December 2026); final decision due by end of Milestone 2 (one date, review M6)
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

FR-CRE-001 to 010 require signed, destination-scoped, status-checkable credentials with optional offline verification, without embedding raw sensitive data. The SRS does not choose a format.

## Decision

Direction (SRS v1.2, FR-CRE-008, FR-CRE-011, FR-CRE-013): native mobile app with a standards-based wallet; issuance by OpenID4VCI so other conformant wallets work; SD-JWT VC for remote presentation, ISO mdoc for proximity, OpenID4VP for presentation, Token Status List for status; verifiers registered with allowed claim sets. No ICAO DTC or DTA in this release, so candidate (c) below is dropped. To confirm by end of Milestone 2: SD-JWT VC and Token Status List were in the IETF RFC Editor queue at the time of the research (docs/research/competitors-traveller-identity.md 3.11), with no RFC number yet.

Earlier analysis, kept for reference: Candidates to evaluate: (a) W3C Verifiable Credentials Data Model 2.0 (W3C Recommendation, 2025); (b) SD-JWT based credentials (IETF RFC 9901, November 2025) for selective disclosure; (c) a compact signed QR payload informed by the ICAO Visible Digital Seal approach (applicability and edition to be verified against ICAO Doc 9303 before selection). The trust model is fixed regardless of format: each destination signs its own authorisation credential with its own issuer key, published through the trust registry; the platform signs only an optional identity-assurance attestation. Status via signed, time-bounded status data with stated freshness.

Issuance path (v1.3, review M3): the node issues directly to the wallet; the Hub keeps only a reference and status projection.

## Consequences

Signing and status are built behind a VNTI interface so the format can be chosen in M2 without rework of issuance logic.

## Alternatives considered

Choose now: premature without border-verifier input. Profile status lists and wallet standards to be verified at decision time.
