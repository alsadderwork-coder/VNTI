# Competitor research: government eVisa, ETA and pre-clearance platforms

Document: VNTI research stream 2 of 3
Date: 14 December 2026
Status: Draft for Ahmad's review. Research only. Nothing here changes the SRS until approved.
Scope: government electronic travel authorisation (ETA), eVisa and pre-clearance systems, and the vendors that build or run them. Covers applicant experience, application and document handling, fees and payments, risk assessment and decisioning, officer case management, carrier interfaces, appeals and redress, notifications and credential issuance. Out of scope (other streams): reusable and digital traveller identity schemes (stream 1); IDV, biometric, screening, financial evidence and API-PNR vendors (stream 3).

## 0. How to read this document

Every statement carries one label:

- [VF] Verified fact: read in the cited official, legal or vendor source during this research.
- [TC] Technical conclusion: derived from verified facts and engineering reasoning.
- [R] Recommendation.
- [A] Assumption.
- [U] Unverified: could not be confirmed from a primary source; do not rely on it.

Source numbers [Sn] refer to section 7. Sources were retrieved on 14 December 2026; several were served from cached copies, noted where the date matters. Vendor statements are reported as vendor claims, not as shipped capability, unless a government source confirms them.

Gaps in the evidence: the CBP ESTA FAQ, the official ETIAS website (travel-europe.europa.eu), the Frontex Travel to Europe app page and the Korean K-ETA pages could not be retrieved by the research tools. ESTA facts below therefore come from the Code of Federal Regulations and the Federal Register, not the CBP FAQ, and K-ETA is not covered.

SRS clause references are to docs/VNTI-SRS-001.md (v1.1).

## 1. Summary

1. [TC] Every government system studied is single-destination: one state (or the Schengen bloc) defines, decides and issues. None offers a reusable verified profile that the traveller can carry to several independent destinations. The closest is Saudi Arabia's KSA Visa platform, which keeps "personal profiles to simplify future applications" for one country only [S22]. VNTI's multi-destination model has no direct government competitor; its competitors are the vendors (SITA, Travizory, Thales, IDEMIA, Veridos, VFS Global, TLScontact) who sell a single-country platform to each government.
2. [TC] The largest gap in SRS v1.1 is the carrier interface. Every mature ETA (ETIAS, UK ETA, ESTA, Canada eTA, Kenya eTA) is enforced at boarding, and IATA's 2026 best practice says a non-physical authorisation that a carrier cannot verify by interactive API (iAPI) or a signed ICAO Digital Travel Authorization (DTA) barcode creates fraud and stranded-passenger risk [S40]. The SRS has a generic verification API (FR-CRE-007, section 11.6) but no carrier board/no-board contract, no outage fallback and no ICAO DTA output.
3. [TC] The second gap is authorisation lifecycle precision. ETIAS separates annulment (conditions never met) from revocation (conditions no longer met) and allows applicant-requested revocation [S2]. UK, US and Canada bind the authorisation to one passport and require a new one when the passport, name or nationality changes [S9][S15][S17]. SRS FR-CRE-006 and section 7.6 cover suspension, revocation, expiry and supersession but leave document binding to "destination policy" and have no annulment state.
4. [TC] Competitors automate most decisions: the EU expects about 97% of ETIAS applications to be approved automatically [S5]; the UK says most ETA applicants get an automatic decision in minutes [S14]. At the same time ETIAS forbids an automatic decision on a risk-indicator hit [S1] and IATA recommends that automatically refused applications be referred to an officer [S40]. The SRS already forbids automatic rejection on a score (FR-POL-008) but does not state the positive rule: configurable automatic grant for clean cases, never automatic refusal, and a record that a decision was automated.
5. [TC] Several competitor features conflict with VNTI's principles and should not be copied as defaults: mobile-only submission (proposed for ESTA [S11]), mandatory social-media collection [S11], "silence means consent" in inter-authority consultation [S1], and solvency checks from card-issuer data (Saudi "Visa by Profile", announced, not live [S23]).
6. [R] Twenty-one candidate SRS additions are ranked in section 6. The top five: (1) carrier verification interface with outage fallback; (2) travel-document binding and automatic invalidation rules; (3) ICAO DTA as an output format for destination authorisations, which also narrows the open ADR-009; (4) explicit automated-grant and refer-not-refuse policy; (5) post-grant re-assessment with distinct annulment and revocation.

## 2. What the SRS already covers (baseline for comparison)

[VF] From docs/VNTI-SRS-001.md:

- Catalogue and products: FR-DST-001 to FR-DST-006 (per-destination products, eligible nationalities, evidence, questions, fee, SLA, validity, stay, renewal, availability state).
- Application lifecycle: FR-APP-001 to FR-APP-015 (independent applications, immutable snapshot, evidence reuse rules, 15 states, RFI with deadline, versioned workflows, audit of transitions, final authority with destination, appeal and reconsideration where configured, optional basket later).
- Fees: FR-PAY-001 to FR-PAY-012 (per-destination fee, taxes, service charges, exemptions, refund policy, server-side confirmation, idempotent callbacks, separate government and platform revenue, hosted checkout, fee timing).
- Policy: FR-POL-001 to FR-POL-010 (no-deploy configuration, versioning, explainability, outcomes, hard constraints versus discretion, no auto-reject on score, override with reason, simulation).
- Credential: FR-CRE-001 to FR-CRE-010 (separate destination authorisation, issuer, validity, signature, suspension, revocation, expiry, supersession, verification API, QR/NFC wallet, offline verification, no admission guarantee).
- Notifications: FR-NOT-001 to FR-NOT-006. Screening notices and review routes: FR-SEC-007. Renewal and passport replacement: section 7.6. Suspension and revocation: section 7.7. Officer portal modules: section 14.2. Representative actor: section 4.

## 3. Feature inventory by system

### 3.1 EU ETIAS (Regulation (EU) 2018/1240)

Status: [VF] Not in operation. The Commission says it will announce the date several months before launch [S4]. Frontex says travellers will need it "starting from the last quarter of 2026" [S5]. [U] A trade source reports that, as of 20 November 2026, no date was set and eu-LISA calls ETIAS "a major focus for 2027" [S6]. Discrepancy: Frontex's Q4 2026 statement versus no announced date at 14 December 2026. Everything below is enacted law, not shipped service.

| Feature | Label | Source |
| :- | :- | :- |
| Fee EUR 20 (raised from EUR 7, effective when operational); waived under 18 and over 70 | [VF] | [S4][S1] Art 18 |
| Validity 3 years or until travel document expiry, whichever first; no right of entry | [VF] | [S2] Art 36 |
| New application possible from 120 days before expiry | [VF] | [S1] Art 15(2) |
| Application by authorised person or commercial intermediary, with their details and a signed representation declaration; abuse reporting form | [VF] | [S1] Art 15(4)-(5), 17(2)(m) |
| Applicant IP address recorded | [VF] | [S1] Art 17(8) |
| Automated checks against EU systems, Interpol, Europol, watchlist and screening rules; hits go to the Central Unit (12 hours to verify) | [VF] | [S1] Art 20, 22 |
| About 97% expected to be approved automatically within minutes | [VF] (Frontex expectation, not measured) | [S5] |
| Manual decision by the National Unit of the responsible Member State; no automatic decision on a specific risk-indicator hit | [VF] | [S1] Art 26, 26(6) |
| Consultation of other Member States: reply within 60 hours; silence counts as positive; negative opinion leads to refusal | [VF] | [S1] Art 28 |
| Request for information (10 days to reply), interview invitation, remote interview if consulate is over 500 km; missing interview is a refusal ground | [VF] | [S1] Art 27 |
| Decision within 96 hours, extended after RFI or interview | [VF] | [S1] Art 30, 32 |
| Verification tool for applicants to check status and validity | [VF] | [S1] Art 31 |
| Refusal grounds; prior refusal does not automatically cause a new refusal | [VF] | [S2] Art 37 |
| Refusal, annulment and revocation notices state grounds, appeal right and time limit, and data protection contacts; appeal under the deciding state's law | [VF] | [S2] Art 37(3), 38, 42 |
| Annulment (conditions not met at issue) separate from revocation (conditions no longer met, e.g. new SIS alert or watchlist entry) | [VF] | [S2] Art 40, 41 |
| Applicant-requested revocation, effective after exit is recorded in EES | [VF] | [S2] Art 41(8) |
| Limited territorial validity on humanitarian, national interest or international obligation grounds, up to 90 days, even if processing incomplete or refused | [VF] | [S2] Art 44 |
| Carrier query with MRZ data and intended Member State; answer "OK/NOT OK" only, not an admission decision; carrier authentication scheme; carrier penalties | [VF] | [S3] Art 45 |
| Fall-back: carriers exempt from verification and penalties during system failure; Central Unit announces failure and recovery | [VF] | [S3] Art 46 |
| Screening rules set by the Central Unit; independent Fundamental Rights Guidance Board advises and reports annually | [VF] | [S1] Art 10, 33; [S5] |
| Retention: validity period, or 5 years after refusal, annulment or revocation; optional 3 more years with consent | [VF] | [S1] Art 54 (via Art 24(6)(c) excerpt) |

### 3.2 EU Entry/Exit System (EES)

| Feature | Label | Source |
| :- | :- | :- |
| Live since 12 October 2025, progressive roll-out; fully operational at all external border points from 10 April 2026 | [VF] | [S7] |
| Records passport data, facial image and fingerprints on first crossing; replaces stamps; detects overstay and identity fraud | [VF] | [S7] |
| Travel to Europe app: pre-registration of document data, facial image and entry questionnaire before reaching the border; Sweden first, pilots in NL, FR, IT in 2026 | [VF] (as of June 2025 release) | [S8] |
| Pre-registration time window | [U] | not found |

### 3.3 United States ESTA

| Feature | Label | Source |
| :- | :- | :- |
| Fee USD 40 since 30 September 2025 (was USD 21), set by statute as three components | [VF] | [S10] |
| Validity 2 years or passport expiry if sooner | [VF] | [S9] |
| Must hold authorisation before boarding an air or sea carrier | [VF] | [S9] |
| ESTA determination not subject to judicial review; denial does not bar a visa application | [VF] | [S9] |
| Revocable at the Secretary's discretion | [VF] | [S9] |
| New ESTA required after new passport, name or gender change, citizenship change, or change behind a "yes" eligibility answer | [VF] | [S9] |
| ESTA Mobile app reads the passport chip by NFC, compares the face with liveness detection, and auto-denies applications whose chip fails Country Signing Certificate validation | [VF] | [S11] |
| About 14.5 million ESTA Mobile responses per year (burden estimate) | [VF] | [S11] |
| Proposed (Dec 2025 notice, comments closed 9 Feb 2026): mobile-only submission, mandatory 5 years of social media, selfie for web and third-party submissions, family data, IP and photo metadata | [VF] that it was proposed; [U] whether adopted as of 14 Dec 2026 | [S11] |
| Redress: DHS TRIP handles "incorrectly denied ESTA" and boarding denials; can issue a Redress Control Number to stop repeat misidentification | [VF] | [S12] |

### 3.4 United Kingdom ETA

| Feature | Label | Source |
| :- | :- | :- |
| Cost GBP 20; multiple journeys, stays up to 6 months, valid 2 years or passport expiry | [VF] | [S14] |
| 24.8 million ETAs issued from October 2023 to end of 2025 | [VF] | [S14] |
| Most applicants get an automatic decision in minutes; apply 3 working days ahead | [VF] | [S14] |
| Carriers confirm permission to travel by automated checks against Home Office records; no ETA, no boarding | [VF] | [S14] |
| Refusal gives a reason; no appeal, apply for a visa instead; cancellation has no appeal or administrative review | [VF] | [S14][S16] |
| App flow: photo of data page, NFC chip read (fallback to OCR with applicant check), face scan for liveness (not for children 9 or under), face photo with override for religious or medical coverings, questions, in-app payment | [VF] | [S13] |
| Apply for others who are physically present in the app; others apply on the web | [VF] | [S13] |
| ETA linked digitally to the passport used; no refunds; changes require reapplication | [VF] | [S13][S15] |
| Mandatory and discretionary refusal and cancellation grounds; ETA confers permission only with the specified passport | [VF] | [S15] |
| Cancellation at the border needs a Higher or Senior Officer; digital, paper and verbal notice | [VF] | [S16] |
| Continuous post-grant re-vetting | [U] (not stated in the sources read) | |

### 3.5 Canada eTA

| Feature | Label | Source |
| :- | :- | :- |
| CAD 7; usually decided in minutes, can take days | [VF] | [S17] |
| Additional document requests by email within 72 hours | [VF] | [S17] |
| Valid up to 5 years or passport expiry; linked to the passport; new passport needs new eTA | [VF] | [S17] |
| Officer decides admissibility on arrival; eTA does not guarantee entry | [VF] | [S17] |

### 3.6 Australia ETA and New Zealand NZeTA

| Feature | Label | Source |
| :- | :- | :- |
| Australian ETA only through the AustralianETA app; needs NFC phone; each person applies separately | [VF] | [S18] |
| AUD 20 service fee; multiple entries for 12 months or passport validity; up to 3 months per visit | [VF] | [S18] |
| Outcome emailed within 72 hours; status in the app; more information requested through ImmiAccount; expedite only for compelling reasons | [VF] | [S18] |
| Travel agents use the app with IATA details; several applicants in one payment; applicant must be physically present | [VF] | [S19][S18] |
| NZ International Visitor Levy NZD 100 collected with the NZeTA or visa, not refundable if declined; listed exemptions | [VF] | [S20] |

### 3.7 Kenya eTA

| Feature | Label | Source |
| :- | :- | :- |
| From USD 30; expedited processing USD 100 extra | [VF] | [S21] |
| Normal processing about 3 business days; expedited immediate | [VF] | [S21] |
| Requires itinerary and accommodation booking in addition to passport and photo | [VF] | [S21] |
| Group application flow; apply on behalf of others; diplomats fee-waived | [VF] | [S21] |
| Approved eTA shown as PDF or in an app at departure and arrival | [VF] | [S21] |
| Refusal: no formal appeal described; email to report | [VF] | [S21] |
| Vendor history and 2025 platform switch issues | [U] (press reports could not be retrieved) | |

### 3.8 Gulf region

| Feature | Label | Source |
| :- | :- | :- |
| Saudi KSA Visa (launched 19 Dec 2023): one platform for Hajj, Umrah, tourism, business and employment visas; linked to 30+ agencies; visa search engine; personal profiles for future applications | [VF] (press report of launch) | [S22] |
| Saudi "Visa by Profile": tourist visa in minutes using card-issuer financial profile of Visa cardholders; expected 2026 | [U] announced only, no official source read | [S23] |
| GCC unified tourist visa: announced, no launch date as of September 2026 | [VF] (press report) | [S24] |
| UAE eVisa for GCC residents: two issuing channels (GDRFA Dubai, ICP), AED 250 plus VAT, eligibility by residence validity and approved profession | [VF] (press report) | [S25] |

### 3.9 Sri Lanka (governance lesson)

| Feature | Label | Source |
| :- | :- | :- |
| eVisa platform launched April 2024 under agreement with VFS Global and GBS Technology Services; suspended by the Supreme Court in August 2024 after fundamental rights petitions; previous ETA system ordered restored | [VF] (law firm report) | [S26] |

### 3.10 Vendors

| Vendor and product | Claimed features | Label | Source |
| :- | :- | :- | :- |
| SITA Travel Authorization (eVisa and ETA) | Web and mobile channels; NFC chip read and liveness; eligibility wizard; document upload; payment; watchlist and risk profiling; case adjudication; in-app credential storage; one unnamed APAC customer with 2M+ ETAs a year | [VF] vendor claim | [S27] |
| SITA eVisa | Configurable visa types, rules and workflows; risk and watchlist checks; case management with escalations and RFI; notifications and status tracking; integrates with SITA Advance Passenger Processing for iAPI-aligned checks; statistics for officials; "more than 1 million eVisas annually" | [VF] vendor claim | [S28] |
| Travizory | Biometric eVisa and ETA, API-PNR, entry/exit, walk-through biometric corridor, single portal for risk and identity with carrier and traveller management; Seychelles named; St Kitts and Nevis eTA with AI risk engine | [VF] vendor and trade press claims | [S29][S30] |
| Thales (Gemalto Visa Management) | 24/7 portal, card payment, back office matching against national and Interpol databases, document authentication, biometric match; 10+ visa management systems behind 1,000+ visa centres; "3 to 4 months" to implement | [VF] vendor claim | [S31][S32] |
| IDEMIA eTA | Online application, automated vetting so officers handle exceptions, pre-arrival risk analysis | [VF] vendor claim, no deployment named | [S33] |
| IDEMIA PaxPress Authorizer | Not an ETA product: biometric token binding face to travel data for airport journeys, galleries erased after departure, traveller consent control | [VF] | [S34] |
| Veridos SmartTravel | Portal, payment, back office with watchlist checks including Interpol; eVisa and eTA with ICAO Visible Digital Seal; officer smartphone app verifying online and offline | [VF] vendor claim | [S35] |
| VFS Global e-Visa | Web and mobile application in 3 to 5 minutes; helpline for client governments | [VF] vendor claim | [S36] |
| TLScontact | Lessons: site built for domestic users failed abroad; single PayPal option deterred users; 23 payment gateways; signed QR codes on e-visas; modular components | [VF] vendor article, June 2024 | [S37] |

### 3.11 Standards and industry guidance

| Item | Label | Source |
| :- | :- | :- |
| ICAO Technical Report "Digital Travel Authorizations" v2.15 (June 2021): defines DTA as a non-physical, electronically enabled authorisation; six-step process; standard data set; barcode as VDS or VDS-NC (type "icao.dta", ES256); signer must chain to the state's eMRTD CSCA; ICAO does not support chips in visas; no revocation mechanism specified | [VF] | [S38] |
| FALP/14 (April 2026) WP/5 proposes Annex 9 changes: States whose non-physical authorisations cannot be verified through iAPI should issue them as DTAs per Doc 9303; describes the barcode as IDB-based | [VF] proposal; [U] adoption status | [S39] |
| Discrepancy: the 2021 TR specifies VDS or VDS-NC; the 2026 working paper says IDB. The current normative encoding must be confirmed against the latest Doc 9303 edition before ADR-009 is closed | [TC] | [S38][S39] |
| IATA CAWG best practice (2026): iAPI is the most robust channel (fewer than 30 countries have it); DTA for global interoperability; offline DTA proof during iAPI outages; 24/7 support line; validate document data at application; refer automatic refusals to officers; problems with PDFs, fake confirmation emails, unknown revocation and multi-leg itineraries | [VF] | [S40] |

## 4. Consolidated feature map against SRS v1.1

Coverage: Covered, Partial, Missing. Every row is challenged.

| # | Feature | Seen in | SRS | Coverage | Challenge and better approach |
| :- | :- | :- | :- | :- | :- |
| 1 | Carrier board/no-board check against valid authorisation | ETIAS, UK, ESTA, Kenya; IATA | FR-CRE-007, 11.6 (generic verifier) | Missing | [TC] Real and enforced in UK and US. A generic credential API leaks too much and does not match airline DCS integration. [R] Add a carrier interface that takes MRZ data plus destination and returns only OK/NOT OK per destination authorisation, answered by the destination's National Node, never the Hub; registered carriers only; no profile data returned; fall-back mode modelled on ETIAS Art 46. |
| 2 | Signed ICAO DTA barcode for the authorisation | ICAO TR, Veridos, TLScontact | FR-CRE-005, 008, ADR-009 open | Partial | [TC] DTA signer must chain to the destination state's CSCA [S38], so the destination government, not the VNTI operator, signs. That fits sovereignty better than a VNTI-signed credential. [R] Issue each destination authorisation optionally as an ICAO DTA signed with the destination's key; keep the VNTI wallet credential as a separate wrapper. Confirm encoding (VDS-NC or IDB) first. |
| 3 | Authorisation bound to one travel document; new passport, name or nationality needs new authorisation | ESTA, UK, Canada | 7.6, FR-ID-010, FR-ID-011 | Partial | [TC] 7.6 leaves this to "destination policy" with no defined rule set. [R] Add per-product binding rule (bound to document / re-link allowed with review / re-application) and automatic status change to "requires re-link" when the bound document is superseded. |
| 4 | Automatic grant for clean cases; no automatic refusal on risk hits; refer automatic refusals | ETIAS, UK, IATA | FR-POL-008 | Partial | [TC] SRS only states the negative rule. [R] State that a destination may enable straight-through grant per product, that any hit, inconclusive or unavailable check routes to an officer, and that the decision record shows "automated" with the rule version. |
| 5 | Annulment distinct from revocation; post-grant re-assessment on new information | ETIAS | FR-CRE-006, 7.7 | Partial | [TC] Annulment has different legal and audit meaning (void from issue). [R] Add annulled state; allow a destination to trigger re-assessment of its own active authorisations when its own sources change. No platform-wide continuous screening. |
| 6 | Applicant-requested revocation of a granted authorisation | ETIAS | FR-APP-007 (withdraw application only) | Missing | [R] Small addition; applicant can surrender an authorisation; effect may be deferred by destination rule. |
| 7 | Refusal, annulment, revocation notices with grounds, appeal route and deadline, data protection contact | ETIAS, UK | FR-APP-014, FR-SEC-007, FR-NOT-003 | Partial | [R] Add structured decision notice per destination: grounds code, legal basis, review route and deadline, controller contact, statement that a prior refusal does not bind future applications where destination law says so. |
| 8 | Redress for misidentification with persistent redress reference | DHS TRIP | FR-SEC-003, FR-MOV-012 | Missing | [TC] Repeated false matches are a known traveller harm. [R] Per-destination redress case and resolved-false-match record used by that destination's screening only; never shared across countries. |
| 9 | Third-party, representative and commercial intermediary applications with declaration and abuse reporting | ETIAS, Australia, Kenya, UK | Section 4 actor only | Partial | [R] Record "submitted by" party and capacity, signed declaration, optional intermediary registry per destination, abuse report channel. Traveller consent still required for evidence reuse. |
| 10 | Group or family application with one payment, individual decisions | Kenya, Australia, UK app | FR-APP-015 (basket across destinations) | Missing | [TC] Different from the basket: one destination, several travellers. [R] Group is a submission and payment convenience only; each person gets an independent application, decision and ledger line. Minors need guardian link. |
| 11 | Native mobile capture: NFC chip read, passive authentication, liveness, auto-deny on failed CSCA validation | UK, Australia, ESTA, SITA | FR-ID-008, FR-BIO-*, FR-CRE-008 | Partial | [VF] Web NFC supports only NDEF, not ISO-DEP, and only Chrome on Android [S41]. [TC] A SvelteKit web portal cannot read ePassport chips; a native app or SDK is required. [R] Add native capture app (or SDK in a wrapper) as P1; keep the web path with OCR and manual review. Reject the ESTA "mobile-only" approach: it excludes users without NFC phones. |
| 12 | Public status and validity check without login | ETIAS Art 31, Kenya, UK | FR-NOT-004 (logged-in portal) | Partial | [R] Rate-limited lookup by reference number plus document number and date of birth, returning status only. |
| 13 | Separate fee components with own beneficiary and refundability (e.g. levy) | NZ IVL, ESTA statutory split | FR-PAY-001, 008 | Partial | [R] Model a fee as lines (government fee, levy, platform fee, expedite) each with beneficiary account, tax treatment and refund rule. |
| 14 | Paid expedited processing | Kenya | FR-PAY-001, FR-DST-002 SLA | Missing | [TC] Commercially real; fairness and security risk if expedite skips checks. [R] Destination-configurable service tier that changes queue priority and SLA only, never the checks; reported separately. |
| 15 | Eligibility wizard before application | SITA, KSA Visa | FR-DST-001, 002 | Partial | [R] Non-binding pre-check by nationality, purpose, stay and document; clearly labelled as guidance, not a decision. |
| 16 | Statutory decision deadlines with clock stop on RFI or interview | ETIAS | FR-DST-002 SLA, 8.2 timers | Partial | [R] Distinguish SLA target from legal deadline; clock-stop reasons recorded. |
| 17 | Interview step, including remote | ETIAS | FR-APP-008, FR-APP-010 manual tasks | Partial | [R] Add interview as a workflow task type with scheduling, outcome and no-show handling. Video provider via adapter. P2. |
| 18 | Inter-authority consultation with deadline | ETIAS Art 28 | 7.3, FR-FED-003..006 | Partial | [TC] "Silence = positive opinion" is a sovereignty and safety risk across independent states. [R] Consultation deadline configurable per bilateral agreement; default on silence is "no response", routed to officer. |
| 19 | Exceptional grant with limited scope (humanitarian, national interest) | ETIAS Art 44 | FR-POL-009 override | Partial | [R] Separate outcome "exceptional limited authorisation" with scope, maximum duration, dual control (FR-AUD-010) and reason. |
| 20 | Screening rule oversight and fundamental rights review | ETIAS Art 10 | FR-POL-003 | Partial | [R] Require independent review and periodic disparity reporting for discretionary screening rules, per destination. |
| 21 | Anti-fraud and unofficial site protection | IATA, Canada | none | Missing | [R] Official domain registry per destination in the catalogue, fee transparency, warning content, verifiable confirmation (signed barcode, not a plain email) so fake approvals are detectable. |
| 22 | Advance notice of rule changes to carriers and agents | IATA | FR-POL-003 effective dates | Partial | [R] Publish product and requirement changes with effective dates through a machine-readable catalogue feed. |
| 23 | Configurable questions with legal basis per field | ETIAS Art 17, ESTA proposal | FR-DST-002 questions | Partial | [TC] Competitors collect broad data (social media, IP, photo metadata). [R] Each question carries legal basis, purpose, retention category and sharing class; a question without a declared basis cannot be published. |
| 24 | Pre-arrival border pre-registration push | EES app | FR-CRE-007, FR-INT-002 | Partial | [R] Phase 3 adapter that sends pre-registration data to a national border system when the destination opts in. |
| 25 | Retention tied to decision type | ETIAS Art 54 | FR-AUD-004 | Covered | [TC] Configurable retention already covers it. |
| 26 | Renewal window before expiry | ETIAS, ESTA | 7.6, FR-DST-002 | Covered | Add window as a product setting only if not implicit. |
| 27 | Fee waivers by age, role | ETIAS, Kenya | FR-PAY-001 exemptions | Covered | None. |
| 28 | Officer offline verification app | Veridos | FR-CRE-009 | Covered | None. |
| 29 | Multiple payment methods and providers | TLScontact, UK, Australia | FR-PAY-001, 011 | Covered | [R] Allow more than one PSP per destination. |
| 30 | Solvency from card-issuer profile | Saudi (announced) | FR-FIN-016 | Partial | [TC] Announced only; raises consent and purpose issues. [R] Treat as one possible financial evidence adapter, opt-in per traveller; not a VNTI feature. |
| 31 | Joint multi-country visa | GCC (announced), Schengen | FR-APP-015 | Partial | [TC] Conflicts with independent decisions unless modelled as a joint product owned by a defined issuing authority. [R] Record as future option only. |
| 32 | Operator exit, reversibility, government data ownership | Sri Lanka, Kenya (press) | Section 19 | Missing | [R] Add NFR: full data export per country in documented formats, operator transition plan, ability to run a national node without the Hub. |

## 5. Where VNTI is already ahead

- [TC] Reusable evidence across independent destinations with per-destination acceptance (FR-APP-005, FR-DST-004). No studied government system offers this.
- [TC] Explicit separation of evidence quality from policy outcome (FR-POL-004) and "not checked" never equals "clear" (FR-SEC-008). Vendor material does not claim this.
- [TC] Separate ledger per destination and separate platform revenue (FR-PAY-007, 008).
- [TC] Missing exit never infers overstay (FR-MOV-010). EES detects overstay from records; VNTI's caution is stricter and appropriate for a non-border operator.

## 6. Ranked candidate additions to the SRS

Priority uses SRS terms (P0 pilot, P1 controlled production). Rank reflects impact on adoption, sovereignty fit and cost.

| Rank | Candidate | Rationale | Recommendation |
| :- | :- | :- | :- |
| 1 | Carrier verification interface (new FR-CAR group) | Without it, a VNTI authorisation cannot replace a national ETA at boarding; IATA flags unverifiable proofs as a fraud vector [S40] | [R] Add as P1: OK/NOT OK per destination from the destination node; MRZ plus destination input; carrier registry and authentication; outage fall-back; audit per query; no profile data. Add pilot acceptance test. |
| 2 | Travel-document binding rules | Universal practice [S9][S15][S17]; prevents an authorisation surviving a passport change silently | [R] Add as P0 product setting and lifecycle status "requires re-link". |
| 3 | ICAO DTA output for destination authorisations | Standard path for carriers without iAPI [S39][S40]; signer chains to destination CSCA [S38] | [R] Add as P1; feed into ADR-009 decision; confirm current Doc 9303 encoding first. |
| 4 | Automated grant and refer-not-refuse rule | Matches ETIAS Art 26(6) and IATA practice; enables scale | [R] Amend FR-POL-008 and add an FR stating the positive rule and automated-decision marking (P0). |
| 5 | Annulment state and destination-triggered re-assessment | Legal precision; needed for audit and appeal | [R] Amend FR-CRE-006 and 7.7 (P1). |
| 6 | Structured decision notices and redress record | Due process; reduces repeat false matches | [R] Add to 6.7 and 6.4 (P0 notice, P1 redress). |
| 7 | Representatives, intermediaries and group submissions | Common traveller and agent need | [R] Add FRs (P1); groups never share a decision. |
| 8 | Native mobile capture with chip read and liveness | Web cannot read chips [S41]; competitors use chip data to reject cloned documents [S11] | [R] Add P1 with web fallback; coordinate with stream 3 for the IDV adapter. |
| 9 | Public status and validity check | Low cost; reduces support load | [R] P1. |
| 10 | Fee lines with beneficiary and refund rule; expedite tier | Real fee structures are multi-part [S10][S20][S21] | [R] Amend FR-PAY-001 (P0 for lines, P1 for expedite). |
| 11 | Operator exit and data portability NFR | Vendor and operator disputes have halted national systems [S26] | [R] Add to section 13 and section 19. |
| 12 | Field-level legal basis for application questions | Guards against over-collection | [R] P0 constraint on the form designer. |
| 13 | Consultation deadlines without silent consent | Sovereignty | [R] Amend 7.3 (P1). |
| 14 | Statutory deadline tracking with clock stops | Legal compliance | [R] P1. |
| 15 | Interview task type | ETIAS-style due diligence | [R] P2. |
| 16 | Exceptional limited authorisation | Humanitarian cases | [R] P1 with dual control. |
| 17 | Eligibility pre-check | Fewer invalid applications and refunds | [R] P1. |
| 18 | Screening rule oversight and disparity reporting | Fairness, explainability | [R] P1, per destination. |
| 19 | Anti-fraud official-channel registry | Scam sites are a known problem for eVisa programmes [S40] | [R] P1 content plus signed confirmations. |
| 20 | Applicant-requested surrender of authorisation | Completeness | [R] P2. |
| 21 | Border pre-registration push | Depends on national border systems | [R] Phase 3. |

Not recommended:

- [R] Mobile-only submission (ESTA proposal): excludes travellers without NFC phones and assisted channels.
- [R] Platform-wide mandatory social media, IP or photo metadata collection: leave any such field to a destination with a declared legal basis (candidate 12).
- [R] "Silence means consent" in consultation as a default.
- [R] Card-issuer solvency profiling as a built-in feature.
- [R] Joint multi-country visa in the initial release.

## 7. Sources

- [S1] Regulation (EU) 2018/1240 (ETIAS), consolidated 18 Nov 2025, EUR-Lex: https://eur-lex.europa.eu/eli/reg/2018/1240/2025-11-18
- [S2] Regulation (EU) 2018/1240, Chapter VI, legislation.gov.uk: https://www.legislation.gov.uk/eur/2018/1240/chapter/VI/data.html
- [S3] Regulation (EU) 2018/1240, Chapter VII, legislation.gov.uk: https://www.legislation.gov.uk/eur/2018/1240/chapter/VII/data.htm
- [S4] European Commission, ETIAS policy page: https://home-affairs.ec.europa.eu/policies/schengen-borders-and-visa/smart-borders/european-travel-information-authorisation-system_en
- [S5] Frontex, About ETIAS: https://www.frontex.europa.eu/what-we-do/etias-ees/about-etias
- [S6] Travel Market News, ETIAS launch timeline (secondary, updated 20 Nov 2026): https://travelmarketnews.com/etias-launch-timeline-update-2026
- [S7] European Commission, EES went live 12 October 2025: https://home-affairs.ec.europa.eu/news/new-entryexit-system-went-live-12-october-2025-10-13_en
- [S8] Frontex, EES pre-registration news release (23 Jun 2025): https://www.frontex.europa.eu/media-centre/news/news-release/frontex-supports-european-countries-with-ees-pre-registration-hHhvfa
- [S9] 8 CFR 217.5, ESTA: https://www.law.cornell.edu/cfr/text/8/217.5
- [S10] Federal Register 2025-16453, CBP fees (28 Aug 2025): https://www.govinfo.gov/content/pkg/FR-2025-08-28/html/2025-16453.htm
- [S11] Federal Register 2025-22461, ESTA and I-94 information collection (10 Dec 2025): https://www.govinfo.gov/content/pkg/FR-2025-12-10/html/2025-22461.htm
- [S12] DHS TRIP, Should I use DHS TRIP: https://dhs.gov/step-1-should-i-use-dhs-trip
- [S13] GOV.UK, Using the UK ETA app: https://www.gov.uk/guidance/using-the-uk-eta-app
- [S14] Home Office, ETA factsheet February 2026: https://homeofficemedia.blog.gov.uk/electronic-travel-authorisation-eta-factsheet-february-2026/
- [S15] Immigration Rules Appendix ETA: https://www.gov.uk/guidance/immigration-rules/immigration-rules-appendix-electronic-travel-authorisation
- [S16] ETA caseworker guidance v10.0 (1 Dec 2026): https://www.gov.uk/government/publications/electronic-travel-authorisation-caseworker-guidance/electronic-travel-authorisation-caseworker-guidance-accessible
- [S17] IRCC, eTA about the process: https://www.canada.ca/en/immigration-refugees-citizenship/services/visit-canada/eta/about.html
- [S18] Australian High Commission Malaysia, ETA: https://malaysia.embassy.gov.au/klpr/ETA.html
- [S19] Home Affairs, AustralianETA app industry guidance: https://immi.homeaffairs.gov.au/supporting/files/australian-eta-app-industry-guidance.pdf
- [S20] Immigration New Zealand, Paying the IVL: https://www.immigration.govt.nz/process-to-apply/applying-for-a-visa/fees-processing-times-and-refunds/paying-the-international-visitor-levy/
- [S21] Kenya eTA FAQs: https://www.etakenya.go.ke/faqs
- [S22] Arab News, KSA Visa platform (Dec 2023): https://www.arabnews.com/saudi-arabia/saudi-arabia-unveils-unified-national-visa-application-platform-2428686
- [S23] FTN News, Visa by Profile and GCC visa (Nov 2025): https://ftnnews.com/travel-news/tours/new-unified-tourist-visa-for-six-gulf-countries-to-launch-in-2026-saudi-arabia-unveils-worlds-first-visa-by-profile/
- [S24] Khaleej Times, GCC visa status (8 Sep 2026): https://www.khaleejtimes.com/uae/one-visa-for-6-gulf-countries-gcc-chief-says-scheme-will-launch-soon
- [S25] Gulf News, UAE eVisa for GCC residents (31 Jul 2026): https://gulfnews.com/living-in-uae/visa-immigration/uae-evisa-for-gcc-residents-eligibility-requirements-fees-and-how-to-apply-1.500625775
- [S26] Legal 500, Sri Lanka suspension of eVisas (Aug 2024): https://www.legal500.com/intelligence/sri-lanka/immigration/suspension-of-evisas
- [S27] SITA Travel Authorization: https://www.sita.aero/solutions/sita-at-borders/trusted-identity/sita-travel-authorization/
- [S28] SITA eVisa brochure: https://www.sita.aero/globalassets/docs/brochures/sita-evisa-brochure.pdf
- [S29] Open Access Government, Travizory profile: https://www.openaccessgovernment.org/travizory-digitizing-borders/175795/
- [S30] Biometric Update, Travizory St Kitts and Nevis (Mar 2025): https://www.biometricupdate.com/202503/travizory-to-deliver-advanced-biometric-eta-system-for-st-kitts-nevis
- [S31] Thales, Electronic travel authorization: https://www.thalesgroup.com/en/markets/digital-identity-and-security/government/eborder/electronic-travel-authorization
- [S32] Thales, eVisa portal: https://www.thalesgroup.com/en/markets/digital-identity-and-security/government/eborder/evisa-portal
- [S33] IDEMIA, eTA solution: https://idemia.com/electronic-travel-authorization-eta-solution
- [S34] IDEMIA, PaxPress Authorizer brochure (Sep 2025): https://www.idemia.com/wp-content/uploads/2025/09/paxpress-authorizer-brochure-092025.pdf
- [S35] Veridos, SmartTravel: https://www.veridos.com/en/smarttravel.html
- [S36] VFS Global, e-Visa solutions: https://www.vfsglobal.com/en/governments/solutions-e-visa.html
- [S37] TLScontact, E-visas key factors (6 Jun 2024): https://www.tlscontact.com/en/insights/digital-transformation/e-visas-key-factors-for-successful-implementation/
- [S38] ICAO, Technical Report Digital Travel Authorizations v2.15 (Jun 2021): https://icao.int/Security/FAL/TRIP/PublishingImages/Pages/Publications/Digital%20Travel%20Authorizations.%20(New).pdf
- [S39] ICAO FALP/14-WP/5 (Feb 2026, rev. Mar 2026): https://www.icao.int/sites/default/files/Meetings/FALP14/Working%20Papers/WP%2005%20-%20Implementation%20Of%20the%20ICAO%20Digital%20Travel%20Authorization%20%28DTA%29%20And%20Related%20Measures/FALP14-WP-5.E.pdf
- [S40] IATA CAWG best practice, non-physical authorizations to travel (2026): https://www.iata.org/contentassets/67e015cf3db1410392cd5b5bb5961a16/2026-06-cawg-bp-non-physical-authorizations-to-travel-final.pdf
- [S41] Chrome for Developers, Web NFC: https://developer.chrome.com/docs/capabilities/nfc

## 8. Open questions for Ahmad

1. Should VNTI aim to be the destination's legal travel authorisation (carrier-enforced, like an ETA), or remain a pre-clearance layer that sits beside a national ETA or visa? Candidates 1 and 3 matter only for the first.
2. Is a native mobile app acceptable alongside the SvelteKit portal? It is needed for chip reading (candidate 8).
3. Should expedited paid processing be allowed at all, given fairness optics with pilot governments (candidate 10)?
