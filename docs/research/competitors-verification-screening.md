# VNTI research: verification, screening and assessment capability vendors

Status: research draft for Ahmad's review. Nothing here is an approved requirement. SRS v1.1 (docs/VNTI-SRS-001.md) is unchanged.
Date: 2026-12-14. Stream: capability vendors behind the five assessment pillars. Out of scope here: reusable digital identity schemes and government eVisa/ETA platforms (covered by the other two streams).

## Evidence labels

Every statement carries one label.

- [F] Verified fact: read on the cited primary page during this research (page access date 2026-12-14 unless noted).
- [C] Technical conclusion: derived from verified facts plus engineering reasoning.
- [R] Recommendation.
- [A] Assumption: needed to proceed, not confirmed.
- [U] Unverified: vendor marketing claim not independently tested, or a point the cited page does not settle.

A vendor page that describes a feature proves only that the vendor advertises it. It does not prove production quality, coverage, or accuracy. Where that distinction matters it is called out.

## 1. Summary

1. [C] The SRS already covers the vendor market's core functions well at the level of "what evidence exists and how it is treated" (provider adapters, evidence not decisions, match states, list versions, OCR not equal to authenticity, open banking preferred over OCR). Most of the gaps are in how strongly evidence is verified, not in missing business functions.
2. [C] The largest missing capability is ePassport chip verification (NFC read plus Passive Authentication against country signing certificates, and chip clone detection). Every major identity vendor reviewed ships it, ICAO describes chip validation as essential when relying on the stored face image, and the SRS does not mention it at all.
3. [C] The second largest gap is biometric injection attack detection (deepfakes and virtual cameras), which is a separate standardised test domain (CEN/TS 18099) from the presentation attack detection the SRS already requires.
4. [C] Several vendor features conflict with VNTI principles and should not be copied as shipped: vendor-held 1:N "known faces" galleries, cross-client link analysis graphs, single authenticity scores passed to decision makers, and vendor-side retention of screening queries.
5. [C] For sovereignty, the strongest pattern found is "run it inside the national node": self-hostable document engines (Regula Web Service on Docker/Helm), self-hostable sanctions matching (OpenSanctions yente), official list feeds, and government-owned passenger data systems (UN goTravel is self-hosted by each Member State). VNTI's adapter model should make processing location a first-class property.

Ranked candidate SRS additions are in section 5.

## 2. Vendor and system inventory

### 2.1 Identity document verification and KYC

#### Regula (Document Reader SDK)

- [F] Features listed: MRZ OCR, barcode recognition, document location, image quality assessment (resolution, glare, focus), ML document type identification, visual zone OCR, transliteration of national scripts to Latin, authenticity control under visible, UV, IR and axial light, IPI presence, photo replacement detection, "document liveness check", RFID chip processing on NFC devices, ISO/IEC 18013-5 mDL support. Source: https://docs.regulaforensics.com/develop/doc-reader-sdk/overview/features/
- [F] Platforms: Mobile SDK, Web Service, Web Components, desktop devices; Web Service installation covers Docker, Helm, Linux, Windows and AWS. Source: same page.
- [F] Electronic document mechanisms documented: BAC, PACE, Passive Authentication (verifies SOD and data group integrity, "does not protect against full copying, or cloning"), Active Authentication (challenge response, DG15), Chip Authentication (detects cloned chips, DG14), Terminal Authentication (EAC, only with CA). Certificate handling via CSCA, DS certificates, PKD and Master Lists; "Regula is neither a PKD participant nor an issuing authority", so customers must obtain Master Lists from the relevant authorities. Source: https://docs.regulaforensics.com/develop/doc-reader-sdk/overview/security-mechanisms-for-electronic-documents/
- [U] Size of the document template database: the features page links to a database file but states no figure; not checked.
- Challenge:
  - [C] Self-hostable server processing on Kubernetes fits VNTI's per-country deployment and keeps document images inside the national node. This is the strongest sovereignty fit among the document vendors reviewed.
  - [C] UV/IR/axial checks need dedicated desktop readers; they apply to assisted enrolment centres or consulates, not to a traveller's phone. The SRS should not imply remote capture can reach the same authenticity level.
  - [C] Regula's statement that customers must source Master Lists themselves confirms that trust anchor management is VNTI's job, not the vendor's (see section 4, item G1).

#### Entrust Identity Verification (formerly Onfido)

- [F] Products: Document report (data integrity, visual authenticity, police record checks), Facial Similarity (Photo, Photo Fully Auto, Video, Motion), Known Faces (compares an applicant against earlier applicants in the customer's Entrust database), Watchlist report (sanctions, PEP, monitored lists, adverse media), Proof of Address (UK only below API v3.3), Identity Enhanced, NFC data extraction from ePassports, Device Intelligence, Repeat Attempts, and Workflow Studio drag and drop orchestration (API v3.4+). Source: https://documentation.identity.entrust.com/getting-started/general-introduction/
- [F] NFC result: `nfc_passive_authentication` (data integrity) and `nfc_active_authentication` (original or cloned chip), each `clear`, `consider` or `null`; combined into an `issuing_authority` breakdown. The page does not describe certificate chain validation. Source: https://documentation.identity.entrust.com/guide/document-report-nfc
- [F] Biometric authentication stores an encrypted biometric token on device or returns it to the customer's server; faces from successful authentications are ingested into the Known Faces gallery and purged after 365 days without a successful interaction. Source: https://documentation.identity.entrust.com/guide/biometric-authentication/
- [U] Data residency regions: not confirmed from official documentation in this research.
- Challenge:
  - [C] The NFC output is a three state verdict without the SOD, DS certificate or chain path. VNTI cannot independently re-verify it, so an Entrust NFC `clear` is vendor evidence, not cryptographic proof held by VNTI. VNTI should require raw chip artefacts (see G1).
  - [C] Known Faces is a vendor-held 1:N biometric gallery. Used across countries' applicants it would contradict FR-BIO-005 (no cross-country 1:N by default) and FR-BIO-004 (templates stay in an approved biometric system). Do not enable it in the Hub without an explicit legal design.
  - [C] Studio-style orchestration duplicates VNTI's own workflow engine. VNTI should call single checks through adapters, not let a vendor workflow decide the sequence, otherwise workflow versioning and audit (CLAUDE.md section 5) split across two systems.

#### Sumsub

- [F] Product areas listed: Email and Phone Verification, Device Intelligence, Questionnaires, ID Verification, Liveness, Non-Doc Verification, Address Verification, Reusable KYC, Sumsub ID, Video Identification, QES, KYB, AML Transaction Monitoring, Travel Rule, Crypto monitoring, Case Management, Workflow Orchestration, Marketplace. Source: https://docs.sumsub.com/
- [F] Reusable KYC: clients "conclude an agreement with other Sumsub clients to share verification data", with Share, Gateway (via a Sumsub ID account) and Networks variants. The overview page does not state consent mechanics, data fields or freshness. Source: https://docs.sumsub.com/docs/reusable-kyc
- [U] NFC verification: marketed (https://sumsub.com/blog/sumsub-launches-nfc-verification/) but the technical depth (PA, AA, CA, chain validation) was not confirmed in documentation.
- Challenge:
  - [C] Sumsub's reusable KYC is a vendor-network version of VNTI's core idea. It shows the market exists, but the vendor network is the trust anchor. VNTI's differentiator must be that the destination country, not a vendor, decides what evidence it accepts and how fresh it must be (FR-KYC-005, section 5.3 valid-until). Detailed comparison belongs to the reusable identity stream.
  - [C] Video Identification is a useful accessibility and fallback path when NFC or liveness fails (see G9).

#### Veriff

- [F] Marketed NFC reading of ePassports and NFC-enabled IDs on iOS and Android, to verify whether documents "have been tampered with". The page does not describe PA, AA or CA. Source: https://www.veriff.com/blog/nfc-verification
- [U] Other Veriff capabilities (injection detection, demographic testing) were not verified from primary documentation in this research.

#### Jumio

- [F] Products named: ID Verification, Selfie Verification, Premium Liveness Detection, Doc Proof, Video Verification, Authentication, Fastfill, Cross-Transaction Risk, Risk Signals, Government Database Checks, Address Checks, AML Screening, Jumio Watch; features include "Barcode, MRZ and NFC Scanning", "Human Review", "Expired IDs", blur and glare detection. Source: https://jumio.com/features/
- [U] Jumio's iBeta Level 2 PAD result is reported by trade press (https://www.biometricupdate.com/202510/jumio-leads-latest-pad-assessments-from-ibeta-with-level-2-compliance); the iBeta letter itself was not read.
- Challenge: [C] "Cross-Transaction Risk" and "Government Database Checks" are the same two patterns seen elsewhere (cross-customer linking and national data source lookups). The first conflicts with data isolation; the second is legitimate only when the destination or issuing state authorises the source.

#### Persona (added; not in the coordinator's list)

- [F] Persona Graph links accounts through device fingerprints, browser fingerprints, IP addresses, email, names, birthdates, phone numbers and document identification numbers; used proactively in workflows and reactively by investigators, with action taken through Cases. Source: https://help.withpersona.com/articles/6atsHmQOjAswNrwMR8NY0R/
- Challenge: [C] Link analysis is effective against organised application fraud, but in VNTI it would correlate travellers across destination applications. If adopted at all, it must stay inside one scope (Hub onboarding fraud, or one national node) and produce review signals, never adverse outcomes (FR-POL-008).

### 2.2 Biometric capture, liveness and matching

#### Standards and independent testing (the real differentiators)

- [F] ISO/IEC 30107-3 PAD testing at iBeta: Level 1 (up to 8 hours per species, artefacts up to $30, 0% penetration allowed), Level 2 (2 to 4 days, artefacts up to $300 such as 3D printed or latex masks, 1% penetration allowed); bona fide rejection limited to 15% for a pass. iBeta is NVLAP accredited and states the result is conformance, "not a certification of the vendor product". Source: https://www.ibeta.com/iso-30107-3-presentation-attack-detection-confirmation-letters/
- [F] CEN/TS 18099:2024 "Biometric data injection attack detection", valid from 16.12.2024: defines injection attacks for enrolment and verification, detection of injection attack instruments, and test plans; presentation attacks are explicitly out of scope because ISO/IEC 30107 covers them. Source: https://www.evs.ee/en/cen-ts-18099-2024
- [F] FIDO Alliance Face Verification certification tests remote identity verification (selfie against ID portrait) with at least 10,000 tests, FRR and FAR, spoof and deepfake resistance measured as IAPAR, and performance across skin tone, age and gender. Source: https://fidoalliance.org/certification-biometric-component-fido-biometric-certification-faq/
- [F] NIST FATE PAD (NISTIR 8491, September 2023) evaluated 82 passive software face PAD algorithms; the track is closed to new submissions. Source: https://pages.nist.gov/frvt/html/frvt_pad.html
- [F] ISO/IEC 29794-5:2025, face image quality, published April 2025: quality measurement for document reference photos, enrolment and probe images. Source: https://www.iso.org/standard/81005.html
- [F] NIST SP 800-63A-4 security table lists, against video or image injection: combined active and passive PAD, authenticated protected channels between device and server, authentication of biometric sensors, and analysis of incoming media for forgery. Against synthetic identity: checks against vital statistics repositories. Source: https://pages.nist.gov/800-63-4/sp800-63a/security

#### iProov

- [U] Vendor claim: Dynamic Liveness is "the first and only solution to achieve both CEN/TS 18099 High and Ingenium Level 4", blocked all injection attempts over 40 days of independent testing at 1.3% false rejection. Source: https://www.iproov.com/infosheets/injection-attack-resilience-in-liveness-proven-not-assumed. The underlying test report was not read; "first and only" is marketing.

Challenge for the whole biometric category:
- [C] Vendor feature lists (liveness, deepfake detection) are nearly identical across vendors. The meaningful comparison is independent test evidence by attack type: PAD (ISO/IEC 30107-3 lab results), injection (CEN/TS 18099 lab results), matching accuracy and demographic differentials (FIDO Face Verification, NIST evaluations). The SRS currently has no requirement to hold or record this evidence.
- [C] PAD conformance alone does not cover the dominant remote attack, which bypasses the camera. FR-BIO-003 records "liveness/presentation-attack detection outcome" but has no injection outcome, and section 12.4 lists "biometric presentation attack" but not injection or deepfakes.
- [C] A test result is tied to a product version and configuration (iBeta states this). VNTI should record the provider version used for each check, which FR-BIO-004 partly does through "method" and provider reference.

### 2.3 Sanctions, PEP and watchlist screening

#### Official sources

- [F] UN Security Council Consolidated List is published at https://scsanctions.un.org/consolidated (formats not verified in this research).
- [F] OFAC publishes SDN and Consolidated lists in an Advanced Sanctions List Standard XML (sdn_advanced.xml), plus legacy XML, CSV and fixed width; advanced files are updated at the same time as other OFAC list products. No delta files are mentioned. Source: https://ofac.treasury.gov/sdn-list-data-formats-data-schemas/frequently-asked-questions-on-advanced-sanctions-list-standard

#### INTERPOL SLTD and I-Checkit

- [F] SLTD holds around 138 million records; searched 3.6 billion times in 2023 with 232,423 hits; queried by law enforcement through I-24/7. Source: https://www.interpol.int/How-we-work/Databases/SLTD-database-travel-and-identity-documents
- [F] I-Checkit lets private sector partners (financial institutions, travel operators) submit identity document data over an encrypted VPN for screening against SLTD and Red Notice linked documents; a match alerts the General Secretariat and the National Central Bureaus concerned, which coordinate follow-up. Source: https://www.interpol.int/en/How-we-work/I-Checkit
- [C] A stolen or lost document check is the single most direct "document validity" signal for a travel pre-clearance product, and SRS section 3.2 already excludes direct INTERPOL access without formal authorisation. The compatible design is an adapter in the destination's national node, operated through that country's NCB, not a Hub connection. Whether VNTI as a platform could be an I-Checkit partner is a governance question, not an engineering one [A].

#### OpenSanctions and yente

- [F] yente is open source and self-hosted as two Docker containers (application and Elasticsearch index), "also works well on Kubernetes"; data refresh checked hourly, releases at least daily; bulk data is CC BY-NC 4.0, so commercial use needs a data licence. Source: https://www.opensanctions.org/docs/self-hosted/
- [C] It needs Elasticsearch, not OpenSearch, per the page; VNTI's stack uses OpenSearch. Compatibility is unverified [U] and must be tested before adoption.
- [C] Self-hosting means screening queries (traveller names, dates of birth) never leave the national node. This is the best sovereignty fit for the sanctions and PEP portion. The aggregated data is still secondary to the official lists (FR-SEC-005).

#### LSEG World-Check One

- [F] API features: ongoing screening option, secondary identifiers such as date of birth to reduce false positives, case editing and rescreening, match remediation and audit trail, opt-in content sets including Media Check. Source: https://www.lseg.com/content/dam/risk-intelligence/en_us/documents/fact-sheets/world-check-one-api.pdf
- [F] Zero Footprint Screening: single name checks "without any screening information being stored by LSEG"; no batch and no ongoing screening, because those require case management that creates a permanent record. Source: https://www.lseg.com/content/dam/risk-intelligence/en_us/documents/brochures/wc1-zero-footprint-screening-api.pdf
- Challenge: [C] Zero Footprint and ongoing monitoring are mutually exclusive in this product. VNTI must choose per country: either vendor-side monitoring (vendor holds a traveller list) or VNTI-side periodic re-screening with zero footprint or self-hosted data. VNTI-side re-screening keeps control and is the better default.

#### ComplyAdvantage, Dow Jones, Moody's

- [U] Not verified from primary documentation in this research. Treated as equivalent commercial PEP/adverse media sources for adapter purposes only.

#### WCC ELISE (name matching)

- [F] WCC describes ELISE as an identity matching system for biographic data "including advanced multicultural name matching", used by EU VIS and supporting EU interoperability (CIR, MID, ETIAS risk assessment). The page shows Arabic name variants and an Arabic to MRZ transliteration example. Source: https://www.eulisa.europa.eu/sites/default/files/documents/ir-2020-11-wcc.pdf
- [C] For VNTI's main corridors (Arabic, Persian, Cyrillic, Chinese scripts), name matching quality determines false positive rates more than list coverage does. FR-SEC-002 and FR-SEC-003 define how matches are treated, but nothing defines matching quality or explainability of the match itself.

### 2.4 Financial capacity evidence

#### Open banking and account data

- [F] Lean Technologies (UAE): permissions for accounts, identity, balance, transactions and more; Insights including Get Income; consent window defaults to 24 hours and can be at most 1 year; Lean's data store retains data for 30 days; UAE flows must follow Al Tareq branding defined by CBUAE / Nebras. A separate v2.0 KSA documentation set exists. Source: https://docs.leantech.me/docs/lean-open-finance-data-integration-guide
- [F] Tink Income Check: income by category over 3 to 12 months (total, max, min, mean, median), account holder names and IBAN, via a PSD2 API covering 19 European countries. Source: https://tink.com/products/income-check
- [F] TrueLayer Verification API: compares a supplied name against the bank account holder name and returns a `match_score`; UK, Germany and Spain in public beta. Source: https://docs.truelayer.com/docs/verification-api-basics
- [F] Plaid Assets: asset report as JSON or PDF with historical balances and transactions; auditor copy for named US auditors; Plaid recommends Assets mainly for underwriting outside the US; Consumer Report by Plaid Check is described as FCRA compliant. Source: https://plaid.com/docs/assets/
- Challenge:
  - [C] There is no global open banking provider. Coverage is per region and regulated per region (CBUAE in the UAE, PSD2 in Europe). The financial adapter must be selected by the traveller's bank country, not by the destination country. FR-KYC-002 has this configurability for KYC but section 6.5 has no equivalent rule.
  - [C] Account holder name match is a distinct assertion (the account belongs to the applicant). Without it, a valid statement can belong to someone else. FR-FIN-006 extracts "account holder" from documents but does not require an ownership check against the verified identity.
  - [C] Consent window and vendor retention (Lean 30 days) are adapter properties. FR-INT-003 already requires adapters to declare data retention constraints; this is covered.
  - [C] Regulatory UI obligations (Al Tareq branding) mean the traveller portal must allow provider-mandated consent screens. Minor but real.

#### Bank statement fraud detection

- [F] Ocrolus Detect: digital modification detection, screenshot detection, AI-generated artifact detection, metadata analysis; a 0 to 100 authenticity score with High/Medium/Low status; highlighted signal visualisation; arithmetic checks mainly on US document types; Resistant AI forensics on any document type. Source: https://docs.ocrolus.com/docs/detect
- [F] Inscribe: forensic (fonts, metadata, file history), network intelligence (reused templates, recycled layouts), semantic inconsistency, pixel-level perceptual detection, transaction extraction, cash flow analysis, plain language explanations. Source: https://www.inscribe.ai/product/overview
- Challenge:
  - [C] FR-FIN-008, FR-FIN-009 and FR-FIN-011 already cover arithmetic, duplicates, metadata, layout and image manipulation. Missing indicators: screenshot submission, AI-generated document detection, and template reuse across applications.
  - [C] Template reuse detection is a cross-applicant signal. Inside one national node it is acceptable; across countries it is the same isolation problem as Known Faces. Restrict it to one node or to hashed template fingerprints with a documented legal basis.
  - [C] A single 0 to 100 authenticity score passed to an officer drifts toward the aggregate score VNTI forbids. Pass indicators with provenance, and let the destination policy decide (FR-POL-004, FR-POL-005).
  - [C] US-centric document models (W-2, 1099) do not cover Gulf, African or Asian bank formats. Accuracy on VNTI's target corridors is unknown [U] and must be measured in a pilot with synthetic and consented samples.

### 2.5 API-PNR and traveller risk assessment systems

- [F] UN goTravel: processes API and PNR, including PNRGOV EDIFACT 11.1 to 18.1; interactive API not yet supported; rule-based targeting and watchlists, with targeting rules that "require justification to prevent unwarranted use"; can query INTERPOL when enabled; sensitive PNR field filtering and full action logging; each Member State hosts and controls its own instance and the UN has no access to production data; free software with annual support contributions of $50,000 to $350,000. Source: https://www.un.org/counterterrorism/en/cttravel/goTravelFAQ
- [F] SITA Advance Passenger Processing: real-time board/no-board, validation of identity, documents, visas and eligibility before departure, watchlist screening at check-in, responses "under 3 seconds", "75+ government customers". Source: https://www.sita.aero/solutions/sita-at-borders/border-intelligence/sita-advance-passenger-processing/
- [F] IDEMIA BorderGuard Targeting: screening, targeting, profiling and investigation analytics, real-time boarding directives to airlines via interactive API, dashboards, modular architecture designed for the new EU API directive. Source: https://www.idemia.com/borderguard-targeting/
- [F] Travizory: biometric eVisa, ETA, API-PNR, entry/exit, a walk-through biometric corridor, pre-travel risk checks; Seychelles named as a deployment. Source: https://www.openaccessgovernment.org/stakeholder/travizory-digitizing-borders/175795/ (trade publication stakeholder page, not vendor documentation).
- [F] Unisys LineSight: listed features are microservices, open source components, data ingest engine, "advanced risk assessment" and "border targeting algorithms"; the listing's data formats are cargo (Cargo IMP, Cargo XML). Source: https://www.applytosupply.digitalmarketplace.service.gov.uk/g-cloud/services/695469756318337. [C] Low relevance to VNTI.
- [F] Regulatory context: EU AI Act Annex III point 7 lists as high-risk, where permitted by Union or national law, AI systems for (b) assessing security, irregular migration or health risks of persons entering a Member State and (c) assisting examination of visa or residence applications including the reliability of evidence. Source: https://ai-act-service-desk.ec.europa.eu/en/ai-act/annex-3
- Challenge:
  - [C] These are targeting systems owned by border agencies. VNTI should not become one: SRS section 3.2 already excludes a global watchlist and a universal score, and FR-MOV-003/004 keep PNR and airline events from being treated as border movement. VNTI's role is to be a data source those systems consume (authorisation status via FR-CRE-007) and to ingest authoritative movement events. Carrier board/no-board integration is in the eVisa/ETA stream's scope and is flagged to it, not analysed here.
  - [C] goTravel's "rules require justification" is a good control VNTI's policy studio lacks. FR-POL-003 requires approval and audit, but not a recorded legal basis or justification per rule.
  - [C] If any VNTI assessment component uses machine learning and a destination is in the EU, Annex III point 7(c) likely makes that component high-risk, with obligations for risk management, logging, human oversight and documentation [C, legal confirmation needed]. Rule-based, explainable policies (FR-POL-005) are the lower-risk baseline. Any ML component should be explicitly flagged and optional per destination.

## 3. Consolidated feature map against SRS v1.1

Status: Covered (SRS clause), Partial, Missing, Reject (conflicts with VNTI principles).

| # | Feature seen in market | Vendors / sources | SRS status | Notes |
|:-|:-|:-|:-|:-|
| 1 | MRZ and visual zone OCR, document type identification | Regula, Entrust, Jumio | Covered: FR-ID-007, FR-ID-009 | |
| 2 | NFC chip read, Passive Authentication against CSCA/PKD | Regula, Entrust, Veriff, Jumio, ICAO PKD | Missing | Gap G1 |
| 3 | Chip clone detection (Active / Chip Authentication) | Regula, Entrust | Missing | Gap G1 |
| 4 | Use chip face image (DG2) as match reference | Regula (chip processing); ICAO PKD FAQ | Missing | Gap G1 |
| 5 | Optical security features (UV, IR, axial, IPI, photo substitution) | Regula | Partial: FR-ID-009 "document validation" undefined | Assisted channels only |
| 6 | Image quality gating at capture | Regula, Jumio, ISO/IEC 29794-5 | Partial: FR-BIO-004 stores "quality" | Gap G5 |
| 7 | Presentation attack detection | All biometric vendors, ISO/IEC 30107-3 | Covered: FR-BIO-003, FR-BIO-007 | |
| 8 | Injection and deepfake attack detection | iProov [U], CEN/TS 18099, NIST SP 800-63A-4 | Missing | Gap G2 |
| 9 | Independent test evidence per provider (PAD level, IAD level, demographic) | iBeta, FIDO, NIST | Missing | Gap G3 |
| 10 | 1:1 selfie to document match | All | Covered: FR-BIO-001, FR-BIO-002 | |
| 11 | Vendor 1:N gallery of past applicants | Entrust Known Faces | Reject as shipped | Conflicts with FR-BIO-004, FR-BIO-005; see G8 |
| 12 | Cross-applicant link analysis (device, IP, email) | Persona Graph, Jumio Cross-Transaction Risk | Partial: FR-ID-012 dedupe only | G8, scoped only |
| 13 | Video identification / assisted session | Sumsub, Jumio | Partial: FR-BIO-007 manual review | G9 |
| 14 | Vendor workflow orchestration | Entrust Studio, Sumsub | Covered by VNTI workflow engine (section 8); do not delegate | |
| 15 | Provider fallback on outage | Orchestration products | Partial: FR-KYC-006 handles failure safely, no fallback chain | G10 |
| 16 | Vendor reusable KYC network | Sumsub | Out of stream; VNTI's own model (section 5.1) | |
| 17 | Official sanctions lists ingestion | UN, OFAC | Covered: FR-SEC-001, FR-SEC-004 (list version) | |
| 18 | Self-hosted sanctions/PEP matching | OpenSanctions yente | Partial: no processing location rule | G6 |
| 19 | Zero-retention vendor screening | LSEG Zero Footprint | Partial | G6 |
| 20 | Ongoing re-screening during authorisation validity | LSEG, ComplyAdvantage [U] | Missing | G4 |
| 21 | Secondary identifiers to cut false positives | LSEG | Covered: FR-SEC-004 match attributes | |
| 22 | Multicultural name matching, transliteration | WCC ELISE | Partial: FR-ID-005, section 5.2 store variants; no matching quality rule | G7 |
| 23 | Stolen/lost document check (SLTD) | INTERPOL, I-Checkit | Partial: FR-SEC-001 generic; section 3.2 forbids direct access | G11 |
| 24 | Open banking balance, transactions, income | Lean, Tink, Plaid | Covered: FR-FIN-003, FR-FIN-012, FR-FIN-016 | |
| 25 | Account ownership name match | TrueLayer, Tink | Missing | G12 |
| 26 | Financial adapter chosen by bank country | Regional market structure | Missing | G12 |
| 27 | Statement arithmetic and anomaly checks | Ocrolus | Covered: FR-FIN-008, FR-FIN-009 | |
| 28 | Screenshot and AI-generated document detection | Ocrolus | Partial: FR-FIN-011 | G13 |
| 29 | Template reuse across applicants | Inscribe | Partial | G13, node scoped |
| 30 | Single authenticity score | Ocrolus | Reject as decision input | Indicators only |
| 31 | API/PNR ingestion and targeting rules | goTravel, IDEMIA, SITA | Out of scope as targeting; movement covered FR-MOV-001..015, FR-INT-002 | |
| 32 | Rule justification / legal basis per policy rule | goTravel | Partial: FR-POL-003 | G14 |
| 33 | AI governance for risk assessment components | EU AI Act Annex III | Missing | G15 |
| 34 | Synthetic identity check against vital records | NIST SP 800-63A-4 | Missing | P2 note in G1 discussion; depends on national sources |
| 35 | Processing location / self-host option per provider | Regula, yente, goTravel | Partial: FR-INT-003 declares country availability and retention, not processing location | G6 |
| 36 | ISO/IEC 18013-5 mDL as identity evidence | Regula | Out of stream (reusable identity stream) | |

## 4. Gap analysis with challenge

Each gap: what the market does, whether VNTI should do it, and the better way for VNTI.

G1. ePassport chip verification. [C] The market ships NFC reading, but vendor outputs differ in depth (Entrust returns clear/consider/null; Regula documents the full mechanism set). ICAO calls chip validation essential when relying on the stored facial image and explains the chain: SOD signature against DSC, DSC against CSCA, CRL check (https://www.icao.int/icao-pkd/frequently-asked-questions). Non-participants can download ICAO Master Lists free (same FAQ). [R] VNTI should: capture SOD, DG1, DG2 and the DS certificate as evidence; perform Passive Authentication itself against a VNTI-managed CSCA trust store (from ICAO Master Lists and bilateral sources, with CRLs); record AA/CA outcome separately; record "chip not present / not readable / not supported" as a distinct state, never as fail; use DG2 as the preferred face reference. Vendors become capture tools, VNTI owns the verdict. This also gives destinations evidence they can re-verify. [A] Enough travellers have NFC-capable phones for this to be the primary path; Veriff states support on Android and iPhone 6S or newer (vendor statement, source above), and real coverage in target corridors is unmeasured.

G2. Injection attack detection. [C] PAD alone does not address camera bypass, deepfakes or emulators. [R] Add an injection outcome separate from PAD and from matching (extending FR-BIO-003), require device-to-server channel integrity for capture sessions (NIST SP 800-63A-4), and add "biometric injection / deepfake" to the section 12.4 threat list.

G3. Provider assurance evidence. [C] Feature parity hides large quality differences; only independent results compare vendors. [R] Extend the FR-INT-003 adapter declaration for biometric and document providers with: ISO/IEC 30107-3 lab and level, CEN/TS 18099 lab and level, demographic differential evidence, product version tested. Destinations can then set minimum levels in policy. Treat "first and only" vendor claims as [U] until the report is read.

G4. Ongoing re-screening. [C] An authorisation can stay valid for months; a listing after issue is not caught today. [R] Add periodic and list-update-triggered re-screening for travellers holding active authorisations, per destination policy, producing a review task, never automatic revocation (section 7.7 flow and FR-SEC-003 still apply). Run it inside the destination node.

G5. Capture quality gating. [R] Measure face image quality at capture against ISO/IEC 29794-5 and reject or retry low-quality capture before submission, with the quality measurement stored per FR-BIO-004. Reduces false non-matches and manual review volume.

G6. Processing location and screening data residency. [C] Sending traveller names to a foreign vendor for screening is itself a cross-border transfer and may disclose the traveller's travel intent. [R] Add "processing location" and "query retention" to adapter declarations; allow each country to require in-node processing; default sanctions screening to official lists plus self-hosted matching, with commercial PEP/adverse media as an optional adapter (FR-SEC-005 already makes it supplemental). Verify yente on OpenSearch or accept an Elasticsearch dependency inside the node [U].

G7. Name matching quality. [R] Require the screening matcher to handle script and transliteration variants, return per-attribute match explanation (name, DOB, nationality, document), and be evaluated against a synthetic multicultural test set before a country goes live. Tie to the existing transliteration fields (FR-ID-005).

G8. Duplicate and repeat-applicant detection. [C] Vendor galleries and link graphs work, but they are cross-scope correlation by design. FR-ID-012 needs duplicate prevention in the Hub vault; that implies a 1:N face search within the vault, which is not "cross-country" in FR-BIO-005 terms but is still a large biometric gallery. [R] Treat Hub-level biometric deduplication as an explicit decision for Ahmad (legal basis, gallery owner, retention). Do not enable vendor galleries. Device and link signals, if used, stay in the Hub onboarding scope and route to review only.

G9. Assisted verification fallback. [R] P2: support an assisted channel (video session or in-person enrolment centre with desktop readers) for travellers whose remote capture or NFC fails, so failure does not become exclusion. Supports accessibility (section 13.5).

G10. Provider fallback. [R] Allow an ordered fallback list per adapter category and country, with the fallback recorded in evidence provenance, so one provider outage does not block applications (complements FR-KYC-006 and FR-INT-007).

G11. Stolen and lost document check. [R] Define a "document status" adapter category in the national node, backed by the country's own systems or its NCB access to SLTD, with "not checked" semantics per FR-SEC-008. The Hub never queries INTERPOL (consistent with section 3.2).

G12. Financial evidence by bank country and ownership. [R] Select open banking providers by the traveller's bank jurisdiction; require an account ownership assertion (name match against the verified identity) before financial evidence counts; send destinations derived assertions (for example "average balance over 3 months meets threshold X"), consistent with FR-FIN-015.

G13. Financial document fraud indicators. [R] Add screenshot detection, AI-generated document indicators and template reuse (node scoped) to FR-FIN-011; present indicators, not a single score.

G14. Policy rule justification. [R] Require each published policy rule that can lead to refusal or review to carry a legal basis and justification text, shown in the explanation (FR-POL-005). Taken from goTravel's control.

G15. AI component governance. [R] Add a requirement that any ML-based assessment component is identified, optional per destination, documented, logged and subject to human oversight, and that legal classification under applicable law (for example EU AI Act Annex III point 7) is confirmed before use in that jurisdiction. Rule-based assessment remains the default.

## 5. Ranked candidate SRS additions

Ranking weighs fraud risk reduced, sovereignty fit, and cost. Priorities use the SRS scheme (P0 pilot, P1 expansion, P2 future). All are [R] and need Ahmad's approval.

| Rank | Addition | Proposed priority | Rationale | Recommendation |
|:-|:-|:-|:-|:-|
| 1 | G1 ePassport chip verification with VNTI-owned Passive Authentication, AA/CA outcome, CSCA trust store, DG2 as face reference | P1 (P0 if the pilot destination requires document authenticity) | Strongest available proof of document authenticity; ICAO guidance; destinations can re-verify; low cost because Master Lists are free and SDKs exist | Adopt. New FR-ID clauses plus a Trust List component in the Hub and nodes |
| 2 | G2 Injection attack detection outcome and capture channel integrity | P1 | Dominant remote biometric attack; not covered by PAD | Adopt. Extend FR-BIO-003 and section 12.4 |
| 3 | G6 Processing location and query retention in adapter declarations; in-node screening default | P1 | Direct sovereignty requirement; cheap to specify now, expensive later | Adopt. Extend FR-INT-003 and FR-SEC-001 |
| 4 | G4 Ongoing re-screening for active authorisations | P1 | Closes the post-issue blind spot; must route to review | Adopt |
| 5 | G11 Document status (SLTD via NCB) adapter category in national node | P1 | High value, legally gated; design keeps the Hub out | Adopt as an optional adapter category |
| 6 | G3 Provider assurance evidence and policy minimums | P1 | Lets destinations set objective bars; avoids marketing-driven procurement | Adopt |
| 7 | G12 Bank-country adapter selection and account ownership assertion | P1 | Prevents borrowed statements; matches real market structure | Adopt |
| 8 | G7 Multicultural name matching quality and explanation | P1 | Main driver of false positives in target corridors | Adopt, with a synthetic test set |
| 9 | G14 Legal basis and justification per policy rule | P0 | Small change to policy studio, strong explainability gain | Adopt |
| 10 | G15 AI component governance | P1 | Regulatory exposure in EU destinations | Adopt as a governance requirement |
| 11 | G5 ISO/IEC 29794-5 capture quality gating | P1 | Fewer false rejections and manual reviews | Adopt |
| 12 | G13 Additional financial fraud indicators | P1 | Incremental to FR-FIN-011 | Adopt |
| 13 | G10 Provider fallback chain | P1 | Availability | Adopt |
| 14 | G8 Hub biometric deduplication | Decision needed | Needed for FR-ID-012 but creates a large gallery | Ask Ahmad; do not adopt vendor galleries |
| 15 | G9 Assisted verification channel | P2 | Inclusion and accessibility | Adopt as P2 |

Rejected for VNTI as shipped: vendor-held 1:N face galleries across applicants, cross-destination link analysis, single authenticity or risk scores as decision inputs, delegating workflow sequencing to vendor orchestration, and building traveller targeting functions.

## 6. Limits of this research

- [U] Not verified from primary documentation: Onfido/Entrust data residency regions, Veriff injection and demographic testing, ComplyAdvantage, Dow Jones and Moody's features, iProov's underlying test report, Regula template database size, yente on OpenSearch, UN Consolidated List formats.
- [C] No vendor accuracy figures are claimed here. Accuracy on VNTI's target documents, scripts and bank formats must be measured in a pilot with synthetic data.
- [A] Pricing and procurement terms were not researched.
- Cross-stream items flagged, not analysed: carrier board/no-board integration and ETA status (eVisa stream), ISO/IEC 18013-5 mDL and vendor reusable KYC networks (reusable identity stream).
