# APEC Business Travel Card (ABTC): feature comparison with VNTI

Date: 15 December 2026. Compared against trunk `d2bf42a` (PR 4 merged), SRS v1.3, `docs/implementation-status.md`.

Evidence labels: **[V]** verified in the cited official source; **[C]** technical conclusion; **[R]** recommendation; **[A]** assumption; **[U]** unverified.

## 1. Sources

- S1 APEC, ABTC and virtual ABTC page: https://www.apec.org/what-we-do/committee-on-trade-and-investment/business-mobility-group/apec-business-travel-card-abtc-and-virtual-abtc
- S2 APEC, FAQ for ABTC clients (updated May 2025): https://www.apec.org/groups/committee-on-trade-and-investment/business-mobility-group/faq
- S3 APEC, Virtual ABTC FAQs for cardholders (2021): https://www.apec.org/-/media/Files/Groups/BMG/2021/Virtual-ABTC-FAQs-for-Cardholders.pdf
- S4 APEC, Performance Review Study of the ABTC Scheme (May 2025): https://www.apec.org/docs/default-source/publications/2025/5/225_bmg_performance-review-study-of-the-apec-business-travel-card.pdf
- S5 APEC, End to End Review of the ABTC (Nov 2014): https://www.apec.org/docs/default-source/publications/2014/11/supporting-continued-growth-in-trade-and-facilitation-end-to-end-review-of-the-apec-business-travel/abtc-final-report_26112014.pdf
- S6 Australia Home Affairs, ABTC for Australian citizens: https://immi.homeaffairs.gov.au/entering-and-leaving-australia/business-travel-card/australian-citizens
- S7 Australia Home Affairs, ABTC foreign applicants: https://immi.homeaffairs.gov.au/entering-and-leaving-australia/business-travel-card/foreign-applicants

Not read: the ABTC Operating Framework itself (S4 names it but it is not public in the sources reached). Anything that depends on it is marked [U].

## 2. How ABTC works

1. **Home economy route [V S1, S2].** The applicant applies once, to the economy whose passport they hold (Hong Kong: permanent residents). The home economy sets forms, fees and screening, runs the criminal check and decides whether to put the applicant forward.
2. **Distribution [V S5].** Home-economy staff upload basic data to the central ABTC Core System and request pre-clearance from the other fully participating economies. Applicants may name priority economies to shorten waiting (S2 Q10).
3. **Independent pre-clearance [V S1, S2].** Each economy decides on its own criteria; "no economy has any influence over the processing timeframes of another". In Australia the ABTC application is by law also an application for a Business Visitor (subclass 600) visa (S7).
4. **Card [V S2, S5].** When economies have answered, the home economy issues one card. The reverse lists the economies that granted pre-clearance. Some economies issue an interim card after priority economies answer. Maximum validity five years, never beyond the passport; the passport number on the card must match the passport used (S7).
5. **Virtual ABTC [V S3].** App version since March 2021: login with a per-application token, real-time status from the ABTC System, offline cache with a visible last-refresh time, screenshot blocking (Android) or warning (iOS), moving holographic watermark. Pre-clearances added, changed or removed, expiry and passport renewal appear on refresh. Lost device: home economy re-issues a link for a new device. Australia issues only virtual cards since 1 March 2021 (S6); Russia accepts only physical cards and offers a visa-sticker permit instead (S1).
6. **Participation tiers [V S2].** 19 fully participating economies give pre-clearance. Canada and the US are transitional: they issue cards and give fast-track lanes but no pre-clearance, and their cardholders cannot get pre-clearance elsewhere.
7. **Benefits [V S2].** Visa-free short business stays (60 or 90 days per visit by economy, S1) in pre-cleared economies, multiple entries, and APEC fast-track lanes at major airports on entry and exit for every cardholder.
8. **Scope [V S2].** Bona fide business people who travel frequently, senior government officials and officials on APEC business. Not for tourism (some economies tolerate it), work, students, family members, athletes, journalists, entertainers.
9. **Lifecycle [V S2, S7].** Renew when the passport changes; report passport number or employer changes to the home economy; report lost cards to the home economy; apply for renewal three months before expiry.
10. **Fees [V S4].** Charged by the home economy, amounts vary (US USD 70, Japan JPY 13,000, PNG PGK 400, Peru PEN 260). Whether destinations charge for pre-clearance: [U], none of the sources reached say so.
11. **Data to destinations [V S5, 2014].** New Zealand received name, date of birth and passport, no photo or company. Batch CSV files were in use. S4 lists limited data sharing and slow manual pre-clearance as current problems.
12. **Known pain points [V S4].** Two to three months or more of processing, repeated data entry at renewal, no reasons for declines (S5), different card numbers for physical and virtual cards, no offline verification, fraud with fake virtual cards, unclear family-member use of lanes.

## 3. Feature by feature

Status: **Have** (built), **Partial**, **Gap** (not built, no conflict), **Conflict** (adopting it as ABTC does it contradicts a VNTI decision).

| # | ABTC feature | VNTI today | Status |
|---|---|---|---|
| 1 | Apply once, reach several countries | One submission creates one independent application per destination (ADR-021, FR-APP-015) | Have |
| 2 | Home economy vets and puts forward the applicant | No home-country role; traveller applies directly, identity is proven at the Hub (KYC, chip, face) | **Conflict C1** |
| 3 | Only citizens of member economies | Any nationality a destination lists as eligible (PolicyEvaluator nationality check) | **Conflict C1** |
| 4 | Data sent to all full members by default, priority economies optional | Traveller picks destinations; package pushed only to those | Partial: no "all destinations" option, no priority flag. Default-to-all is **Conflict C5** |
| 5 | Each economy decides independently, own timeline | Per-destination workflow, decision, decision targets | Have |
| 6 | Pre-clearance has legal effect of a visa per destination law | Legal effect per destination law (SRS 2.3) | Have [C] |
| 7 | Decline reasons not shared, no redress | Decision reasons, reconsideration by a different supervisor (FR-APP-014) | Have, better than ABTC |
| 8 | Status tracker | Traveller tracking in portal and app | Have |
| 9 | One card listing all pre-cleared economies | One SD-JWT VC per destination authorisation, signed by that node (ADR-026) | **Conflict C2** |
| 10 | Interim card after priority economies | Each authorisation is usable as soon as that destination grants | Have, better |
| 11 | Pre-clearances added later appear on refresh | Apply to a new destination at any time; new credential offer | Have |
| 12 | One validity date for the card (max 5 years, never beyond passport) | Validity set per destination product | **Conflict C4** (minor) |
| 13 | Physical card | Digital only | Gap, decision D1 |
| 14 | Virtual card: login, live status, offline cache with last refresh | Android app, Token Status List usable offline until `exp` | Have; "last refreshed" shown to officer: [U] not checked |
| 15 | Anti-screenshot: blocking, moving watermark | No screen-capture blocking found in the app code; verification is cryptographic (QR, OpenID4VP) | Gap (cheap); [C] signed presentation makes a screenshot useless to a verifying officer, a visual-only check is not |
| 16 | Lost device: re-issue to new device | A fresh offer is created after each issuance, so a second device can be loaded; the old device's credential stays valid | Partial: no "revoke lost device" |
| 17 | Participation tiers (full vs lanes-only) | All participating countries are equal | Gap |
| 18 | Fast-track lanes at major airports, entry and exit, for all cardholders | No lane entitlement; border verification API and border-system write-back exist | Gap |
| 19 | Passport + card at entry and exit, passport number must match | Authorisation bound to one passport; carrier and border check by MRZ | Have |
| 20 | 60 or 90 days per visit, multiple entries | Stay duration per product; movement compliance (FR-MOV) | Have; rolling-window rules (Russia 90 in 180) [U] not checked |
| 21 | Business and officials only; no tourism, work, family | Product per destination with permitted purpose and traveller categories | Have (configuration) |
| 22 | Business evidence (role, registered business trading in APEC; automatic qualifiers in Australia) | Evidence by product; no employer or sponsor object | Partial |
| 23 | Report employer change | Not modelled | Gap |
| 24 | Passport change forces renewal or reissue | Re-link per destination (FR-ID-017), continuity check (FR-ID-011) | Have, better |
| 25 | Renewal reminder, "same as last time" renewal | Profile reuse exists; no expiry reminder found in code | Partial |
| 26 | Fee charged once by home economy | Each destination charges its own fee (ADR-006) | **Conflict C3** |
| 27 | Central Core System run by one member (Australia) | Hub run by the operator; each country runs its node | Have [C]; governance differs |
| 28 | Data exchanged: minimal biographic | Package per application, scoped per product | Have |
| 29 | Programme statistics (sex, business type) | Country reports; FR-ADM-005 programme metrics not built | Partial |

## 4. Conflicts for Ahmad

**C1. Home-country sponsorship and member-citizens only.** ABTC is a club of member governments vetting their own citizens for each other. VNTI is destination-direct: any traveller a destination accepts, identity proven by the Hub. Adopting the ABTC rule would:
- exclude travellers whose country does not participate (for example a Jordanian passport holder applying to SA or AE, unless Jordan joins);
- add a third government role, the home authority, with power to approve, cancel and handle lost cards across all destinations;
- clash with the rule that no country's approval transfers to another (research F20), because destinations would rely on the home country's criminal check.
[R] Keep destination-direct as the default and add an optional **home-country attestation**: a member country can sign "citizen in good standing, no conviction on record" as evidence, and each destination's product decides whether to require it, accept it, or ignore it (same mechanism as FR-DST-004). This gets the ABTC benefit without making it a gate.

**C2. One card versus one credential per destination.** ABTC's home economy prints one card naming everyone who pre-cleared. In VNTI each destination signs its own authorisation; a single Hub-signed card would have the operator assert other countries' decisions, which ADR-002 and the per-country keys rule out.
[R] Keep per-destination credentials and add a **combined card view** in the app (and an optional printable sheet): one screen with photo, passport number and the list of valid destinations with their dates, built from the separately signed credentials. Verifiers still check the destination's own credential.

**C3. Fees.** ABTC charges once, at home. VNTI charges per destination.
[R] Keep per-destination fees. If a programme fee is wanted, model it as a Hub fee line (the fee ledger already names government or platform recipients) on top of destination fees, not instead of them.

**C4. One expiry date.** ABTC has one card expiry; VNTI dates differ per destination.
[R] Optional product setting "align expiry with the programme validity" capped by passport expiry; the combined view shows the earliest and each date.

**C5. Distribute to everyone by default.** ABTC sends the application to all full members. VNTI pushes the profile only to the destinations the traveller chooses (purpose limitation, per-application push decided 14 Dec).
[R] Add a "select all accepting destinations" button and priority flags, never an automatic send to all.

## 5. Gaps that do not conflict (build list if approved)

1. Combined card view in the app, printable sheet (C2).
2. Participation tier per country: full (decides applications) or lanes-only (honours the fast-track benefit, takes no applications).
3. Facilitation benefits per product, starting with fast-track lane entitlement on entry and exit, published to the destination's border system through the existing write-back adapter. Needs an SRS clause because border lanes are not a VNTI concept today (SRS 9.1.1 rule 6).
4. "Select all" and priority destinations in multi-destination submission.
5. Optional home-country attestation as evidence (C1).
6. Employer or sponsor on the profile, with change reporting that opens a review in each destination that requires it.
7. Expiry reminders and a one-step renewal reusing the last application.
8. Lost device: traveller or support revokes the credentials held on a device (status list) and re-issues to a new device.
9. Screen-capture blocking in the Android app (FLAG_SECURE) and an animated watermark on the card screen, plus "last refreshed" shown to the officer.
10. Programme metrics (FR-ADM-005), anonymised.

## 6. Decisions needed

- D1 Physical card: needed for countries that refuse digital (Russia does today under ABTC)? [R] Not for the pilot; the printable sheet covers the gap.
- D2 C1: destination-direct with optional home attestation [R], or the full ABTC home-sponsor model.
- D3 C3: per-destination fees only [R], or add a programme fee.
- D4 Scope of the next round: which of section 5 to build.

## 7. Limits of this comparison

- The ABTC Operating Framework, cancellation rules and the full data set exchanged were not available in the sources reached [U].
- Whether pre-clearing economies charge a fee [U].
- VNTI app behaviour was checked from code and ADRs, not on a device.
