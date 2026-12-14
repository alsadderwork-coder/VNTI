# Assumptions and open items for hand-over

Updated: 14 December 2026. One list of every assumption made while finishing the roadmap without Ahmad's step-by-step answers (his instruction of 14 December 2026: continue, decide on the recommended option after 30 minutes without a reply, record it here), and every item that cannot be finished without him or without real environments.

Each assumption can be overturned; the "Change cost" column says what that would take.

## Assumptions

| # | Area | Assumption | Basis | Change cost |
|---|---|---|---|---|
| A1 | Messaging | Pilot runs on PostgreSQL outbox and signed HTTP federation, no Kafka or Redis (ADR-025) | Ahmad, 14 December 2026, "You can run it its fine" read as acceptance | Transport behind `IFederationTransport` and the outbox relay; a Kafka relay replaces the HTTP sender |
| A2 | Screening | Three synthetic sources stand for official sanctions, national watchlist and commercial PEP data. Any official source unavailable makes the whole check Unavailable; commercial data alone never counts as screening and never produces more than a possible match | FR-SEC-005, FR-SEC-008 | Rules in `ScreeningAggregation` |
| A3 | Re-screening | A hit counts as new when its source, match type and match attributes were not seen before for the application; a new list version alone does not reopen a review. Unavailable re-screening is retried on the next pass | FR-SEC-010 wording "new or changed match" | `ScreeningAggregation.Signature` |
| A4 | Timers | An unanswered request for information returns the case to the officer (never a refusal); expired authorisations show as Expired to the traveller | FR-APP RFI deadlines, FR-CRE | `SvcScheduledJobs` |
| A5 | Cross-country requests | Travellers see cross-country requests about them in their data export; requests are routed even when the traveller never applied to the source country | Transparency default; source country decides (FR-FED-004) | Export field and hub routing rule |
| A6 | KYC and biometric providers | Identity verification runs once at the Hub with a provider chosen by nationality; each destination accepts evidence by declared processing location and assurance level (rule `providerAccepted`), otherwise the finding needs an officer (manual verification, FR-ID-008). Pilot registrations: sim-kyc-global (EU, default) and sim-kyc-gulf (AE, GCC nationalities); assurance levels are synthetic. Missing injection detection is recorded as NotChecked, never clear; failed liveness or injection goes to review, never an automatic refusal. Fingerprint and iris are not simulated | Matches SRS FR-KYC-002/007 and FR-BIO-006..008 without inventing a certification scheme | `Providers:Kyc` config and product rules |
| A7 | Chip Passive Authentication and CSCA trust store | VNTI runs Passive Authentication itself at the Hub (SOD signature, Document Signer chain to an approved CSCA, CRL, DG1 and DG2 hashes, DG1 document number bound to the declared passport). A chip that cannot be decided (no approved CSCA, no current CRL) is "Unverifiable", never "Failed". CSCAs enter the trust store by import plus approval from a second platform administrator; CRLs are accepted only if they verify against the CSCA. Destinations receive the SOD, DG1 and the CSCA and CRL used, and re-run Passive Authentication themselves; DG2 (face image) is neither stored after verification nor disclosed. The pilot seeds the simulator's synthetic CSCAs at Hub start with two seed actors standing in for the two administrators. Active Authentication and Chip Authentication need the native app and are not built. CRL signatures: RSA PKCS#1 v1.5 and ECDSA only | FR-ID-015/016 say VNTI performs PA and destinations re-verify against the same material; minimises biometric disclosure | `Seed:TrustMaterialFromSimulator`, trust store endpoints |

## Open items that need Ahmad or real environments

| # | Item | Why it cannot be finished here |
|---|---|---|
| O1 | Real provider contracts (KYC, deduplication, screening lists, SLTD through each NCB, payments, notifications) | Procurement and credentials; every port has a simulator |
| O2 | Legal basis: vault controller, deduplication gallery, cross-country exchange agreements, retention periods per country | Legal and country agreements |
| O3 | MFA for travellers and officers | Deferred by Ahmad (SRS deviation recorded) |
| O4 | Production hardening (M8): mTLS, trust entry revocation and root rotation, threat model, penetration test, load tests, backup and restore drills | Needs real environments |
