# ADR-028: APEC Business Travel Card feature alignment

Status: Accepted for implementation (15 December 2026). D2 decided by Ahmad; the other choices are recommended options taken under his standing instruction and can be overturned (hand-over list A46 to A53).
Date: 15 December 2026
Deciders: Ahmad (D2, and "you can now apply the new update"); recorded by the implementation thread

## Context

Ahmad asked for the full feature set of the APEC Business Travel Card (ABTC) and to be told about conflicts with the VNTI flow. The comparison is in `docs/research/abtc-feature-comparison.md` (sources: APEC ABTC page and FAQ, virtual ABTC FAQ, 2025 performance review, 2014 end-to-end review, Australian Home Affairs pages). VNTI already covered one application reaching several countries, independent decisions, status tracking, digital credential, passport re-link and offline status. Five ABTC rules conflict with VNTI decisions (C1 to C5), and ten features were missing.

## Decision

1. **Home country (C1, Ahmad's choice, 15 December 2026).** Travellers keep applying directly to destinations. A participating country may offer a **home-country attestation** to its own citizens: the traveller asks for it from the Hub, the home node's officer issues or refuses it, and the home node signs it (JWS with its federation key, type `vnti-home-attestation+jwt`, audience `vnti:destinations`). It states citizenship and that the home country found no criminal conviction on record, binds to the passport through a salted digest of issuing country, document number and date of birth, and expires (at most 5 years, never after the passport). Each product sets `homeAttestation` to `none` (default), `accepted` (sent when held) or `required` (no submission without one). The destination re-verifies the signature against the trust bundle in the `homeAttestation` workflow activity; a result other than passed goes to an officer. An attestation is evidence, never an approval: no destination is bound by it, and revoking it does not touch existing authorisations.
2. **One card (C2).** Each destination keeps signing its own authorisation. The traveller portal and the Android app show a **combined card**: photo-free summary with name, passport, and every valid destination with its validity and fast-track entitlement, built from the separately signed authorisations; the portal version prints. No Hub-signed combined credential, because the Hub would then assert other countries' decisions (ADR-002).
3. **Fees (C3).** Fees stay per destination (ADR-006). A programme fee, if wanted, is a fee line with recipient `platform` (already supported by FR-PAY-008) in the products that agree to carry it. No home-country fee.
4. **Expiry (C4).** An authorisation never outlives its passport (already enforced at grant). No cross-destination alignment of dates, because that would let one destination's decision change another's; the combined card shows each date.
5. **Distribution (C5).** The traveller chooses destinations. The portal adds "select all destinations accepting applications" and a **priority** flag per destination; priority is carried to the destination and orders that destination's queue after the decision target. Nothing is sent to a destination the traveller did not choose.
6. **Participation tier.** Each node publishes a country profile: participation `full` (takes applications) or `lanesOnly` (honours fast-track lanes, takes no applications), whether it offers home-country attestations, and a public description of its fast-track lanes. The Hub catalogue shows it and refuses submissions to a lanes-only country; the node refuses them too.
7. **Fast-track lanes.** A product sets `benefits.fastTrackLanes`. The grant records it on the authorisation; the compact credential, the SD-JWT VC (always visible claim `fast_track`), the border verification answer and the border-system write-back carry it. Admission stays the destination's decision at the border.
8. **Employer.** The profile holds an optional employer (organisation, role, country, registration number), encrypted in the vault. A product sets `identity.employer` (send it) and `identity.employerRequired`. When the traveller changes it, every destination that received it in an active authorisation's application gets an `Traveller.EmployerChanged.v1` message and opens a review task for an officer; nothing changes status automatically.
9. **Renewal.** The Hub reminds the traveller once, 90 days (configurable) before an authorisation expires. One-step renewal creates a new application to the same destination and product (current version) with the earlier answers, the current profile and a link to the application it renews.
10. **Lost device.** The traveller can cancel every wallet copy: each destination retires the authorisation's status list position (kept as INVALID forever), assigns a new one, withdraws offers and sends a fresh offer. Compact credentials and border checks by passport are unaffected.
11. **Screen protection.** The Android app blocks screenshots and screen recording on every screen (`FLAG_SECURE`), animates a watermark on the card screen and shows when status was last refreshed. A test build made with `VntiAllowMirroring=true` leaves the block out, so a real phone can be tested from a computer (Ahmad, 29 December 2026); it is off by default and a release build ignores it.

Not built: a physical card (D1, recommended no for the pilot; the printable combined card covers carriage on paper; reversed by ADR-035 on 15 December 2026); lanes-only border verification of other countries' credentials (needs a cross-issuer verifier agreement, open item O6); programme statistics (FR-ADM-005, needs country agreements).

## Consequences

- New messages: `Catalogue.CountryProfile.v1`, `HomeAttestation.Request.v1`, `HomeAttestation.Result.v1`, `Traveller.EmployerChanged.v1`, `Authorisation.WalletReset.v1`. New optional fields in `SubmissionPackageV1` (priority, home attestation, employer, renewal link); older nodes ignore them.
- New tables: hub `country_profile_entry`; vault `home_attestation`, traveller employer column, draft priority, renewal and reminder columns; node `home_attestation_case`, `retired_status_index`, application priority, authorisation fast-track.
- The home node sees only its own citizens' requests and only what the traveller consented to send for that purpose.

## Alternatives considered

- Full ABTC home-sponsor model (only citizens of members, home government first): rejected by Ahmad; would exclude non-member nationals and make destinations depend on another country's vetting.
- Hub-signed combined card: rejected, see decision 2.
- One expiry for all destinations: rejected, see decision 4.
