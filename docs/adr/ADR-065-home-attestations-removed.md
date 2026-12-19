# ADR-065: Home-country attestations removed; destinations use the first approval

Status: Accepted for implementation (Ahmad, 19 December 2026 08:47 UTC, officer portal walkthrough item 25). Details are assumptions A300 to A302.
Date: 19 December 2026
Supersedes: the home-country attestation part of ADR-028 (FR-PRG-001 to FR-PRG-003)
Related: ADR-049 (home or primary country approves first)

## Context

ADR-028 (15 December) gave member countries an optional attestation for their own citizens: citizenship and no conviction on record, signed and passport-bound, requested by the traveller and issued by a home supervisor. Since ADR-049 (17 December) the home country, or the primary country of a non-member citizen, decides first on the same application. Two separate home-country judgements of one person confuse officers and travellers.

## Decision

1. The attestation is removed: the government portal page, the traveller's request on the profile and apply pages, the line on the combined card, the permission `home-attestation.decide`, the `homeAttestation` workflow activity and the node and home services behind them.
2. Each destination service states how it uses the first approval of the traveller's home or primary country: `none` (not sent), `accepted` (sent when there is one, shown to officers, usable in conditions) or `required` (the application to this country can be submitted only after another country approved; checked at apply and again at intake).
3. The submission package carries `FirstApprovedV1`: which country approved first, whether it is the home or the primary country, and when. The workflow fact `application.firstApproved` replaces `application.homeAttestation`.

## Consequences

- Home migration 0018 drops the country profile flag. The old attestation tables (vault `home_attestation_record`, node `home_attestation_case`) stay, unused, until a later clean-up decides what happens to their rows.
- Seed packs use `firstApproval` instead of `homeAttestation`.
- The first approval is a fact about this application, not a signed credential: a destination cannot verify it outside VNTI.
