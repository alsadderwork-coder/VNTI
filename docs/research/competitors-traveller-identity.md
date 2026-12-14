# Competitor and scheme research: reusable and digital traveller identity

Document: VNTI research stream 1 of 3
Date: 14 December 2026
Status: Draft for Ahmad's review. Research only. Nothing here changes the SRS until approved.
Scope: reusable and digital traveller identity and credential schemes, wallets, and trusted traveller programmes. Out of scope (other streams): government eVisa, ETA and pre-clearance platforms; IDV, biometric, screening, financial and API-PNR vendors.

## 0. How to read this document

Every statement carries one label:

- [VF] Verified fact: read in the cited primary or official source during this research.
- [TC] Technical conclusion: derived from verified facts and engineering reasoning.
- [R] Recommendation.
- [A] Assumption.
- [U] Unverified: could not be confirmed from a primary source; do not rely on it.

Sources were retrieved on 14 December 2026. Several pages were served from cached copies; where the cache date matters it is noted. Marketing claims by vendors are reported as claims, not as shipped capability, unless an official or government source confirms them.

SRS clause references are to docs/VNTI-SRS-001.md (v1.1).

## 1. Summary

1. [TC] No competitor does what VNTI proposes as a whole: a reusable verified profile plus independent, fee-charging, per-destination pre-clearance decisions. The schemes found fall into three groups: (a) document-derived credentials that carry passport data (ICAO DTC, SITA/Indicio, Apple Digital ID, DigiYatra international); (b) wallet and protocol frameworks (EUDI Wallet, OpenID4VC, IATA One ID); (c) trusted traveller membership programmes run by one country (Global Entry and partners). VNTI overlaps each group in part.
2. [TC] The strongest lessons for VNTI are about how the traveller holds and discloses data, not about assessment: verifier registration and attribute entitlements, traveller-visible disclosure logs, pairwise pseudonyms, holder binding, standard issuance and presentation protocols, and chip-verified passport data.
3. [VF] ICAO DTC guidance says a DTC MUST be issued by a Travel Document Issuing Authority. [TC] VNTI therefore cannot issue a DTC. It can consume and verify one as evidence. Any VNTI material that says "VNTI DTC" would be wrong.
4. [TC] Several features seen in competitors conflict with VNTI's sovereignty rules and should be rejected or constrained, notably reuse of a travel credential by hotels and car hire, and any "known" or "trusted" traveller label that reads as a universal safety status (SRS section 1.1, FR-CRE-010).
5. [R] Fifteen candidate SRS additions are ranked in section 5. The top five are: verifier registry with attribute entitlements; per-destination pairwise subject identifiers; eMRTD chip verification and DTC-VC acceptance; a traveller disclosure log; and a standards-based credential profile that closes ADR-009.

## 2. What the SRS already covers (baseline for comparison)

- [VF] Reusable profile separate from applications and authorisations: sections 5.1, 5.4, 5.5; FR-CRE-002.
- [VF] Random, opaque traveller ID: FR-ID-003. Credential carries a "subject pseudonymous identifier": section 5.6.
- [VF] Multiple documents, replacement and re-linking: FR-ID-006, FR-ID-007, FR-ID-010, section 7.6. MRZ/OCR capture is named; eMRTD chip reading is not.
- [VF] Signed credential, issuer and destination scope, validity, status, suspension and revocation, verification API, QR/NFC and mobile wallet (SHOULD), offline verification (SHOULD), no admission guarantee: FR-CRE-001 to FR-CRE-010, section 7.7.
- [VF] Credential format and trust model are open: ADR-009.
- [VF] Purpose-bound cross-country requests, source decides, full audit: FR-FED-003 to FR-FED-006, section 7.3. No raw templates or bank statements by default: FR-FED-007, FR-BIO-004.
- [VF] Consent records with purpose and withdrawal; consent not a substitute for legal basis: FR-AUD-005, FR-AUD-006. Data subject access and erasure: FR-AUD-007.
- [VF] National IdP registration: FR-ID-001. MFA: FR-ID-002. [VF] Per project memory, Ahmad deferred MFA and national IdP federation (ADR-020, recorded SRS deviation).

## 3. Scheme and competitor inventory

### 3.1 ICAO Digital Travel Credential (DTC)

Sources: ICAO, High Level Guidance explaining ICAO DTC, https://icao.int/Security/FAL/TRIP/Documents/High%20Level%20Guidance%20explaining%20ICAO%20DTC.pdf ; ICAO, Guiding Core Principles for the development of a DTC, v5.0 October 2025, https://www.icao.int/sites/default/files/TRIP/Publications/GM-GuidCorePrincip_Develop_DTC.pdf ; ICAO TRIP Symposium 2025, Chamberlain, https://www.icao.int/sites/default/files/Meetings/TRIP-Symposium-2025/Presentations/SESSION6/Chamberlain.pdf

Features:
- [VF] Three types. DTC-1: virtual component (DTC-VC) derived from the eMRTD chip, with the physical passport acting as the physical component (DTC-PC). DTC-2: issuer creates a separate DTC-PC (card or phone) linked to the VC; the eMRTD remains as backup. DTC-3: no underlying passport book; considered for emergency travel documents.
- [VF] DTC-VC is the issuer-signed copy of passport data; each DTC-VC has exactly one cryptographically linked DTC-PC.
- [VF] Pre-arrival use: authorities receive the DTC-VC (MRZ data and facial image) and validate it remotely; at the border the traveller is matched to the pre-vetted credential by face. A receiver can request only specific data groups.
- [VF] Security relies on the unbroken signature chain to the issuing authority; altering or re-signing data elements breaks it. Passive authentication and chip or active authentication per Doc 9303-11.
- [VF] Core principles: DTC MUST be issued by a Travel Document Issuing Authority (principle 8); MUST be backward compatible with existing inspection systems (principle 5); revoking a DTC MUST NOT revoke the eMRTD (principle 6); revoking the eMRTD automatically revokes all underlying DTCs (principle 7); holder must consent to transmission of the DTC-VC; transmission MUST be secure and privacy protective (principle 9).
- [VF] Spec status: DTC-VC Technical Report approved 2020; DTC-PC phase 1 approved 2023; phase 2 (mobile phone as DTC-PC) and transmission protocols in progress, with drafts tabled at TAG-TRIP November 2025.
- [VF] Pilots: Finland DTC-1 pilot reported under 8 seconds per border crossing versus about 25 seconds at kiosks; Netherlands also ran a DTC-1 pilot.

Challenge:
- [TC] DTC-1 is mature enough to consume today. DTC-2 on phones and the transmission protocol are not finished; building on them now risks rework.
- [TC] VNTI cannot issue a DTC (principle 8). VNTI's own credential is a destination authorisation, not a travel document, and must never be presented as a DTC.
- [TC] Principle 7 (passport revocation cascades to DTCs) is a lesson VNTI lacks: when a passport is reported lost, stolen or revoked by its issuer, VNTI evidence and any authorisation linked to that document must react. FR-ID-010 covers replacement initiated by the traveller, not revocation reported by an issuer.
- [TC] Fits sovereignty well: the traveller transmits a credential signed by their own state; VNTI does not become the source of truth for passport data.

### 3.2 ICAO Digital Travel Authorization (DTA), ICAO Datastructure for Barcode (IDB) and Visible Digital Seal (VDS)

Sources: ICAO FALP/14-WP/5, April 2026, https://www.icao.int/sites/default/files/Meetings/FALP14/Working%20Papers/WP%2005%20-%20Implementation%20Of%20the%20ICAO%20Digital%20Travel%20Authorization%20%28DTA%29%20And%20Related%20Measures/FALP14-WP-5.E.pdf ; ICAO VDS-NC Technical Report, https://icao.int/vdsnc-spec

Features:
- [VF] A DTA is a non-physical travel authorization carried in a 2D barcode (printed or on screen), based on the IDB specification, with a standard data set and a verifiable digital signature. It is designed for online application and digital issuance.
- [VF] FALP/14 was invited to endorse a new Recommended Practice that States issuing non-affixed authorizations not verifiable through iAPI should issue them as DTAs under Doc 9303, plus amendments to Annex 9 RPs 9.16 to 9.18 on pre-travel verification through iAPI and Electronic Travel Systems.
- [VF] VDS-NC signer certificates may be carried in the barcode; CSCA certificates and CRLs are distributed bilaterally or through the ICAO PKD (master list).
- [U] Whether FALP/14 endorsed the DTA RP, and the Doc 9303 edition that will carry the DTA, were not confirmed.

Challenge:
- [TC] For a destination authorisation, the DTA is the closest ICAO-native format. It is aimed at governments issuing authorizations, which is exactly what VNTI destinations do. This is directly relevant to the open ADR-009.
- [TC] A barcode is the right fallback for travellers without a compatible wallet and for verifiers without network. It does not offer selective disclosure, so its content must be minimal.
- [R] Track the DTA specification; do not commit to it until the Doc 9303 text is published.

### 3.3 IATA One ID

Sources: IATA One ID programme page, https://www.iata.org/en/programs/passenger/one-id/ ; IATA fact sheet, Verifiable Credentials and One ID, https://www.iata.org/contentassets/1f2b0bce4db4466b91450c478928cf83/oneid-factseet-verified-credentials.pdf ; IATA fact sheet, Digitalization of Admissibility, https://www.iata.org/contentassets/1f2b0bce4db4466b91450c478928cf83/oneid-factsheet-digitalization-admissibility.pdf

Features:
- [VF] Recommended Practices RP 1701o (Contactless Travel), RP 1701p (Digitalization of Admissibility), RP 1701q (Biometric Handling).
- [VF] Contactless travel: passenger shares a biometric image and journey information in advance, then passes airport touchpoints without repeatedly showing documents.
- [VF] Digitalization of Admissibility: passengers obtain travel authorizations from governments in advance and prove admissibility to the airline without disclosing unnecessary data; goal is remote check-in and arriving at the airport "Ready to Fly". End state is a government-issued digital approval held as a VC in the traveller's wallet. Once iAPI exists, governments tell airlines admissibility through the iAPI response.
- [VF] IATA recommends W3C VCs and DIDs. Alpha VC schemas for passport, visa and ICAO DTA existed by December 2023; IATA stated these did not yet fully support selective disclosure or zero-knowledge proof, and described W3C VCs for travel documents as "not yet mature".
- [VF] IATA One ID Certification: independent assessment of airlines, airports and technology providers against the RPs.
- [VF] IATA reports 50+ airlines, 40+ airports and 25+ government entities in PoCs, pilots or implementations. [TC] This is a participation count, not a count of production deployments.

Challenge:
- [TC] The airline is a verifier that VNTI's SRS does not name. If a VNTI destination authorisation is to cut boarding friction, the airline needs to check it, but only as "valid for this flight: yes or no", not the authorisation content.
- [TC] IATA's own fact sheet says its W3C VC schemas lacked selective disclosure as of December 2023. Since then the OpenID HAIP profile (section 3.11) standardised on SD-JWT VC and mdoc instead. [R] Do not pick IATA's alpha schemas as VNTI's format.
- [TC] Certification against published practices is a useful idea for VNTI national nodes and verifiers (see candidate 15).

### 3.4 EU Digital Identity Wallet (EUDI Wallet)

Sources: EUDI Architecture and Reference Framework (ARF) 1.7.0, https://eudi.dev/1.7.0/architecture-and-reference-framework-main/ (redirect from the official GitHub pages); European Commission, implementing regulations milestones, https://ec.europa.eu/digital-building-blocks/sites/x/jQB4Kg

Features (ARF section in brackets):
- [VF] Formats: ISO/IEC 18013-5 mdoc for proximity; otherwise SD-JWT VC profiled by HAIP (4.4.3.4).
- [VF] Protocols: OpenID4VCI for issuance; OpenID4VP for remote presentation over the W3C Digital Credentials API (4.3.3). Proximity over NFC, BLE or Wi-Fi Aware with QR or NFC engagement under ISO/IEC 18013-5 (4.4.2).
- [VF] Relying party registration: relying parties register with their Member State, including the attributes they intend to request; Access Certificate Authorities issue access certificates (3.11, 3.17, 6.4.2).
- [VF] Trusted Lists for wallet providers, PID providers, attestation providers and access CAs (3.5).
- [VF] User transaction log dashboard of past interactions (2.2).
- [VF] User can request data erasure from a relying party under GDPR Article 17, and report a suspicious relying party to the data protection authority, from the wallet (2.2, 4.3.3).
- [VF] Pseudonyms for authentication without revealing identity, using WebAuthn and passkeys (2.5, 4.7).
- [VF] Wallet Unit Attestation issued by the wallet provider attests the wallet and its secure cryptographic device meet requirements (3.3, 4.3.2, 6.5.3).
- [VF] Relying party checks the attestation and the wallet unit attestation are not revoked (6.6.3.7, 6.6.2.4).
- [VF] Embedded disclosure policy (issuer says which relying parties may receive attributes), zero-knowledge proofs and combined presentations are listed as topics still under development (1.7, 3.11).
- [VF] Implementing regulations adopted in December 2024, May 2025 and July 2025; the Commission states wallets are set to launch at the end of 2026.

Challenge:
- [TC] The EUDI ARF is the most complete public reference for the holder side of VNTI. Its relying party registration plus access certificates is a direct, standards-based answer to VNTI's "authorised verifiers" (FR-CRE-007) and purpose limitation.
- [TC] The traveller-facing transaction log is a feature VNTI lacks entirely. VNTI already records every push and federation request (FR-FED-006); showing the traveller their own disclosures is low cost and high trust. Caveat: some destination-side screening requests may legally have to be withheld from the subject; the log must respect FR-ID-014's "subject to legal restrictions".
- [TC] Erasure and DPA reporting from the wallet assume a single legal regime (GDPR). VNTI spans jurisdictions; a generic "request to destination controller" route is portable, DPA reporting is not.
- [TC] ZKP, embedded disclosure policy and combined presentations are not finished in the EU framework. Adopting them now would be speculative.
- [A] Non-EU travellers will not hold an EUDI Wallet; EU travellers will. Accepting EUDI PID as identity evidence is therefore a partial, not general, onboarding route.

### 3.5 EU Digital Travel application and EU DTC pilots

Sources: European Commission fact sheet, EU Digital Travel application, https://ec.europa.eu/commission/presscorner/api/files/attachment/879609/Facthseet%20-%20Commission%20proposes%20an%20EU%20Digital%20Travel%20application%20for%20easier%20and%20safer%20travel.pdf ; EUR-Lex procedure 2024/670, https://eur-lex.europa.eu/procedure/EN/2024_670 ; ICAO TRIP 2025, Hansson and Bonn, https://www.icao.int/sites/default/files/Meetings/TRIP-Symposium-2025/Presentations/SESSION6/HANSSON-AND-BONN-REVISED2-2speakers-joint-PPT.pdf ; AKD Croatia, DTC project, https://eid.hr/en/mobile-identitity/dtc/about-project

Features:
- [VF] Proposal for a Regulation establishing an EU Digital Travel application (procedure 2024/670). Travellers create a DTC in the app and submit it in advance for faster border checks; use is voluntary; eu-LISA develops it; available from 2030; from 2030 DTCs can be stored in the EUDI Wallet.
- [U] Legislative status of 2024/670 as of December 2026 (adopted or not) could not be confirmed from EUR-Lex.
- [VF] Finland: first DTC use 1 September 2023, about 8 seconds border crossing, 90 percent positive satisfaction; new EU-funded pilot October 2025 to 2027 with live travellers; planned tests include DTC derivation, transmission protocol "yet to be developed", exit checks by facial image only.
- [VF] Croatia and Finland pilot: EUR 2.3 million from DG HOME; DTC added to the Certilia wallet, which requires an electronic identity card registered in the app first; lets citizens announce arrival in advance; integrated with the border control system.

Challenge:
- [TC] The EU path confirms the "submit DTC in advance, face match at the border" pattern is moving to regulation. A VNTI destination authorisation that is already linked to a chip-verified passport fits that flow.
- [TC] The Croatian pilot gates DTC on a strong national eID already in the wallet. VNTI's FR-ID-001 email-only registration is a weaker starting point; assurance must come from chip verification and biometrics, not from the account.

### 3.6 SITA Digital Travel Credential and Aruba Happy One Pass (with Indicio)

Sources: SITA blog, 27 June 2024, https://www.sita.aero/pressroom/blog/digitally-transforming-travel-starts-with-the-gold-standard-digital-travel-credential-dtc/ ; IATA presentation, Aruba Happy One Pass and IATA One ID, https://www.iata.org/contentassets/06c4cf2ba09649008de86be7898af8fa/15.15_michael-zureik_internationaltravel-with-aruba-happy-one-pass-and-iata-one-id_approved.pdf ; Ledger Insights, 20 March 2023, https://www.ledgerinsights.com/sita-indicio-decentralized-identity-passports-aruba/

Features:
- [VF] (vendor source) SITA and Indicio deployed a DTC in Aruba in March 2023; passengers derive a DTC from their passport, use it for pre-approval before travel, and cross by looking into a SITA FacePod; passengers consent to share selected information.
- [VF] (IATA-hosted presentation) Aruba Happy One Pass is the digital wallet; steps include biometric enrolment and Aruba travel authorization; e-gates use a biometric gallery hosted by the Aruba government; pilot from November 2023, scheduled go-live 15 November 2024; Delta named as airline partner.
- [VF] (trade press) Credential could also be used at hotels and car hire.
- [U] Whether Aruba went live on 15 November 2024 and current volumes were not confirmed from an Aruban government source.

Challenge:
- [TC] The gallery model (government-hosted biometric gallery for arriving travellers) is the practical mechanism behind "seconds at the e-gate". It sits in the destination's own system, which fits VNTI sovereignty if the destination node receives the enrolment, not the Hub.
- [TC] Reusing a travel credential at hotels and car hire is purpose creep. It conflicts with VNTI's purpose limitation (FR-FED-003, section 1.1). [R] Reject for VNTI authorisations.
- [TC] Vendor claims of "world's first DTC" are marketing; ICAO principle 8 means a SITA-derived credential is only a DTC if the passport authority is the issuer. The term needs care in VNTI bids.

### 3.7 DigiYatra (India)

Source: ICAO ATConf/7 WP/200 (2026), https://www.icao.int/sites/default/files/Meetings/2026/ATconf7/WPs/ATCONF7.2026.WP.200.EN.pdf

Features:
- [VF] Facial templates stored only on the passenger's phone (decentralised wallet); no central biometric database.
- [VF] Airport biometric data purged from local airport servers within 24 hours after departure.
- [VF] Domestic enrolment via Aadhaar OTP and selfie, or DigiLocker and other government ID.
- [VF] VCs shared with the e-gate on a consent-only basis for day-of-travel processing.
- [VF] Operational at 39 domestic airports, over 30 million departures processed; under 10 seconds processing.
- [VF] International proof of concept at five gateways: NFC read of the e-passport chip, verification against the issuing country's PKI, creation of ICAO DTC type 1 and 2; encrypted token shared with the departure airport on explicit consent; purge 24 hours after departure.
- [TC] These figures are India's own submission to ICAO, not an independent audit.

Challenge:
- [TC] Two transferable patterns: (a) time-boxed, consent-triggered release of a biometric reference to the place of use, with automatic purge; (b) chip read plus PKI verification as the identity anchor. Both fit VNTI.
- [TC] Phone-only template storage would conflict with destinations that require their own enrolment record. For VNTI the destination decides; the Hub should not hold templates (consistent with FR-BIO-004).

### 3.8 Known Traveller Digital Identity (KTDI, World Economic Forum)

Sources: WEF white paper page, 18 October 2021, https://www.weforum.org/whitepapers/accelerating-the-transition-to-digital-credentials-for-travel-lessons-from-ktdi-a-public-private-collaboration-for-secure-and-seamless-travel ; WEF press release 2019, https://www.weforum.org/media/world-economic-forum-consortium-launches-paperless-canada-netherlands-travel-pilot/

Features:
- [VF] Started 2018 with the Canadian and Dutch governments and private partners to pilot digital travel credentials for paperless travel between the two countries; WEF published lessons in October 2021 as a playbook for adopting privacy-preserving digital travel credentials.
- [U] Whether KTDI ran with live travellers, and its claimed features (traveller-built reputation, attestations from trusted entities), were not confirmed from the source pages read.

Challenge:
- [TC] The "known traveller" concept accumulates attestations into a portable reputation. That is close to the "universal safety" framing the SRS forbids (section 1.1). [R] Learn from the playbook; do not adopt the "known traveller" framing or language.

### 3.9 Apple Digital ID (passport-derived)

Source: Apple Newsroom, November 2025, https://www.apple.com/newsroom/2025/11/apple-introduces-digital-id-a-new-way-to-create-and-present-an-id-in-apple-wallet/

Features:
- [VF] Created by scanning the US passport photo page, reading the passport chip to check authenticity, a selfie and a sequence of facial and head movements.
- [VF] Accepted in beta at TSA checkpoints at more than 250 US airports for domestic identity checks.
- [VF] Data encrypted and stored on device; Apple states it cannot see when, where or what was presented; only the data needed is shared after Face ID or Touch ID approval; no need to hand over the device.
- [VF] Apple states it is not a replacement for a physical passport and cannot be used for international travel.

Challenge:
- [TC] Proves consumer-grade chip read plus liveness onboarding at national scale, and that platform wallets will hold passport-derived credentials. VNTI could accept such credentials as identity evidence where verifiable, but the holder ecosystem is proprietary and acceptance depends on Apple's verifier programme. [U] Apple verifier terms for non-US relying parties were not researched.

### 3.10 Trusted traveller programmes: US Global Entry and partner arrangements

Source: CBP, Trusted Traveler Program FAQ, https://www.cbp.gov/travel/trusted-traveler-programs/global-entry/frequently-asked-questions ; CBP, International Arrangements, https://www.cbp.gov/travel/trusted-traveler-programs/global-entry/international-arrangements

Features:
- [VF] Renewal opens one year before expiry; if renewal is submitted before expiry, benefits continue up to 24 months after expiry while pending.
- [VF] Interview at an enrolment centre, or Enrollment on Arrival after conditional approval at participating airports.
- [VF] Passport data updated by the member in the online account ("Update Documents"); name change requires an in-person visit.
- [VF] Non-citizen members must keep visa information updated, or the kiosk may miscalculate admission dates.
- [VF] Partner arrangements exist (for example Germany EasyPASS, Korea SES, Netherlands Privium, Mexico Viajero Confiable, Taiwan e-Gate, Panama Global Pass), some with extra fees or interviews; Korea SES has an extra USD 100 fee.
- [VF] Listed ineligibility grounds include false information, criminal convictions or pending charges, customs or immigration violations, and inadmissibility. The FAQ page does not describe an appeal process.
- [VF] Global Entry Mobile app lets members validate arrival before entering the inspection area.

Challenge:
- [TC] Partner arrangements are bilateral and each country vets separately, which matches VNTI's model. VNTI's advantage is a shared, reusable profile and one application channel; this is a genuine differentiator to state in proposals.
- [TC] "Benefits continue while renewal is pending" is a concrete business rule VNTI's section 7.6 does not express. It must be destination-configurable; VNTI must not assume it.
- [TC] Opaque denial without stated redress is a known criticism of such programmes. VNTI already has appeal and reconsideration state (section 5.4); keep it.

### 3.11 Credential standards stack (status check for ADR-009)

Sources: OpenID Foundation, OpenID4VP 1.0 final approved, https://openid.net/openid-for-verifiable-presentations-1-0-final-specification-approved/ ; OpenID Foundation, DCP tag page, https://openid.net/tag/digital-credentials-protocols/ ; OpenID4VC High Assurance Interoperability Profile 1.0, https://openid.net/specs/openid4vc-high-assurance-interoperability-profile-1_0.html ; IETF datatracker, SD-JWT VC, https://datatracker.ietf.org/doc/draft-ietf-oauth-sd-jwt-vc/ ; IETF datatracker, Token Status List, https://datatracker.ietf.org/doc/draft-ietf-oauth-status-list/

- [VF] OpenID4VP 1.0 approved as Final Specification, announced 10 July 2025.
- [VF] OpenID Foundation published "OpenID for Verifiable Credential Issuance 1.0 Final Specification Approved". [U] Approval date not shown on the page read.
- [VF] HAIP 1.0 status Final, 24 December 2025. Profiles OpenID4VCI, OpenID4VP, W3C Digital Credentials API, SD-JWT VC and ISO mdoc; ecosystems choose which format.
- [VF] SD-JWT VC: draft-ietf-oauth-sd-jwt-vc-28 (30 November 2026), IESG state RFC Editor Queue, no RFC number yet.
- [VF] Token Status List: draft-ietf-oauth-status-list-21 (June 2026), RFC Editor Queue, no RFC number yet.
- [A] ADR-009 states SD-JWT is RFC 9901 and W3C VC Data Model 2.0 is a 2025 Recommendation. Not re-verified in this stream.

Challenge:
- [TC] The EUDI Wallet, HAIP, and the DigiYatra and Apple patterns converge on SD-JWT VC or mdoc with OpenID4VCI and OpenID4VP. W3C VC with DIDs (IATA's 2023 choice) is the outlier for high-assurance government use. This narrows ADR-009 materially.
- [TC] SD-JWT VC and Token Status List are in the RFC Editor queue, so final text is near; the risk of building on them is low but not zero.

### 3.12 National digital identity as an onboarding source: UAE PASS (example)

Source: UAE Government portal, The UAE PASS app, https://u.ae/en/about-the-uae/digital-uae/digital-transformation/platforms-and-apps/the-uae-pass-app

- [VF] Single mobile login to government services, digital signing and signature verification, a digital vault to store and share official documents, face recognition registration in under 5 minutes, profile updates.
- [U] Whether UAE PASS can be used by a non-government relying party such as a VNTI operator, and its assurance levels, were not verified from the public page.

Challenge:
- [TC] National eIDs (UAE PASS, Aadhaar via DigiYatra, EUDI PID) are the strongest onboarding evidence available for their own residents. FR-ID-001 names national IdPs, but ADR-020 deferred federation. That deferral is fine for the pilot; the SRS should still treat a national eID assertion as identity evidence with its own assurance level, not merely as a login method.

## 4. Consolidated feature map against the SRS

Coverage: Covered, Partial, Missing. "Fit" is fit with sovereignty and data isolation.

| # | Feature | Seen in | SRS coverage | Fit | Challenge and better approach |
|---|---|---|---|---|---|
| F1 | eMRTD chip read with passive and chip or active authentication against the issuing state's CSCA | ICAO DTC, DigiYatra intl, Apple Digital ID | Partial: FR-ID-007 names MRZ/OCR only; FR-ID-008 adapter | Good | [TC] Chip PA is the strongest, cheapest identity anchor; OCR alone is forgeable. [R] Add explicit requirement; CSCA trust anchors from ICAO PKD or bilateral. |
| F2 | Accept an ICAO DTC-VC as identity evidence; VNTI never issues a DTC | ICAO DTC, EU DTA app, SITA | Missing | Good | [TC] Principle 8 forbids VNTI issuing. [R] Accept DTC-1 VC as an evidence type with integrity verified, no re-signing. |
| F3 | Source-document revocation propagates to linked evidence and authorisations | ICAO DTC principle 7 | Partial: FR-ID-010 and 7.6 cover traveller-initiated change; 7.7 covers officer revocation | Good | [R] Add trigger: issuer-reported lost, stolen, revoked document suspends linked evidence and notifies each destination node holding an authorisation linked to it; destination decides the outcome. |
| F4 | Holder wallet with selective disclosure | EUDI, HAIP, IATA, Apple | Partial: FR-CRE-008 SHOULD wallet; 5.6 prefer claims | Good | [R] Make selective disclosure a MUST for the authorisation credential; verifier sees only the claims its entitlement allows. |
| F5 | Standard issuance and presentation protocols (OpenID4VCI, OpenID4VP, W3C DC API, ISO 18013-5 proximity) | EUDI, HAIP | Missing (ADR-009 open) | Good | [R] Close ADR-009 on HAIP: SD-JWT VC remote, mdoc proximity, Token Status List. Interop with EUDI and national wallets for free. |
| F6 | Privacy-preserving status lists | EUDI, HAIP | Covered in intent: FR-CRE-004, 006, 009 | Good | [TC] Per-credential status queries let the issuer see where and when a traveller is checked. [R] Use list-based status, cached by verifiers, to avoid tracking. |
| F7 | Published trust lists of issuer and verifier keys | EUDI Trusted Lists, ICAO PKD | Partial: ADR-009 trust registry; FR-FED-008 | Good | [R] Add FR: Hub publishes a signed trust list of national issuer keys and accredited verifiers; each country controls its own entries. |
| F8 | Verifier (relying party) registration with per-verifier attribute entitlements, authenticated to the holder | EUDI access certificates | Partial: FR-CRE-007 "authorised verifiers" undefined | Strong | [TC] Converts purpose limitation into an enforced technical control. [R] Add registry: each verifier registered by its country, with allowed claims and purpose; wallet shows who is asking. |
| F9 | Traveller-visible disclosure and transaction log | EUDI dashboard | Missing: FR-FED-006 is platform audit; FR-ID-014 profile view | Strong | [R] Show each push, attestation request and verification event (country, data scope, purpose, time), except where a destination's law requires withholding. |
| F10 | Data subject request routed to the controller that holds the data | EUDI erasure request | Partial: FR-AUD-007 | Good | [R] Route requests about pushed data to the destination node as controller; Hub does not decide for it. Skip DPA reporting (single-regime feature). |
| F11 | Pairwise pseudonymous subject identifiers per destination | EUDI pseudonyms | Partial: FR-ID-003 single random ID; 5.6 subject pseudonym | Strong | [TC] One ID in every push lets two destinations correlate a traveller without legal basis. [R] Derive a distinct subject ID per destination; mapping kept only in the Hub vault. |
| F12 | Holder binding: credential bound to a device key and to the traveller's face | DTC-PC, EUDI WUA, Apple | Missing | Good | [R] Bind authorisation credentials to a holder key; border use relies on face match to the chip portrait. Wallet attestation only if VNTI ships its own wallet. |
| F13 | Consent per transmission | ICAO DTC, DigiYatra, SITA | Covered: FR-AUD-005, 006; per-application push decision | Good | [TC] Already strong. Keep the rule that consent never replaces legal basis. |
| F14 | Arrival readiness package: time-boxed, consented release of face reference to destination border gallery, auto purge | Aruba, Finland, DigiYatra | Missing; constrained by FR-FED-007, FR-BIO-004 | Conditional | [TC] Gives the e-gate speed benefit; it is a biometric disclosure. [R] Destination-optional, consent plus legal basis, push to destination node only, purge after configured window. Destination already has the portrait if it accepts DTC-VC. |
| F15 | Airline verification of authorisation ("Ready to Fly") | IATA RP 1701p, ICAO DTA via iAPI | Partial: FR-CRE-007; 6.13 integrations | Conditional | [TC] Overlaps stream 2. [R] Airline gets a yes or no for the travel date only, through the destination's iAPI where it exists. No content. |
| F16 | Barcode fallback for the authorisation (IDB or VDS) | ICAO DTA, VDS | Partial: FR-CRE-008 QR SHOULD | Good | [R] Minimal signed barcode as fallback; align to IDB once DTA text is in Doc 9303. |
| F17 | National eID or PID as identity evidence with assurance level | UAE PASS, EUDI PID, Aadhaar | Partial: FR-ID-001 login only; deferred by ADR-020 | Good | [R] Model a national eID assertion as evidence with assurance level, separate from login. Implementation after pilot. |
| F18 | Assisted or in-person enrolment channel | Global Entry interview and EoA, Croatia | Partial: FR-ID-008 manual verification | Good | [R] Configurable workflow step for in-person capture by an authorised agent or officer. |
| F19 | Benefits continue while a renewal is pending | Global Entry | Missing: 7.6 silent | Good if configurable | [R] Destination-configurable rule; default off. |
| F20 | Reciprocal or partner recognition | Global Entry partners, ABTC | Partial: 7.3 evidence request | Risky | [TC] Must never become transitive trust (one country's approval implying another's). [R] Only as explicit, signed recognition of a specific finding under an agreement, used as evidence. |
| F21 | Conformance and certification of nodes, wallets and verifiers | IATA One ID Certification, OpenID conformance | Missing | Good | [R] P2: publish a VNTI conformance profile and test suite. |
| F22 | Mobile phone as DTC-PC | ICAO phase 2 | Not applicable | n/a | [TC] Not specified yet. [R] Watch only. |
| F23 | ZKP, combined presentations, embedded disclosure policy | EUDI 1.7 open items | Missing | n/a | [TC] Not mature. [R] Watch; revisit at Phase 4. |
| F24 | Credential reuse by hotels, car hire and commerce | SITA (trade press) | Contrary to FR-FED-003 | Poor | [R] Reject. |
| F25 | "Known" or "trusted traveller" portable reputation | KTDI concept, trusted traveller naming | Contrary to section 1.1, FR-CRE-010 | Poor | [R] Reject the framing; keep bounded attestations (FR-MOV-013). |

## 5. Ranked candidate additions to the SRS

Ranking weighs sovereignty value, traveller trust, interoperability and cost. Proposed priorities use the SRS P0, P1, P2 scale. Wording is draft for Ahmad's approval.

1. Verifier registry and attribute entitlements (F8). [R] P0. Proposed text: "Each credential verifier MUST be registered by its country with a purpose and an allowed claim set; presentations MUST be limited to that set; the holder MUST be shown the verifier identity before disclosure." Rationale: turns purpose limitation into an enforced control; standard pattern in EUDI.
2. Per-destination pairwise subject identifiers (F11). [R] P0. "Data pushed to or credentials issued for a destination MUST use a destination-specific subject identifier; the mapping MUST exist only in the Hub vault." Rationale: prevents cross-country correlation without legal basis, cheap now and expensive to retrofit. Needs an ADR amending ADR-004.
3. eMRTD chip verification and DTC-VC acceptance (F1, F2). [R] P0 for chip passive authentication where the document has a chip; P1 for DTC-VC intake. Rationale: highest-quality identity evidence, aligns with ICAO and EU direction. Also state explicitly that VNTI does not issue DTCs.
4. Traveller disclosure log (F9). [R] P1. Rationale: low cost, uses existing audit; strong trust signal for governments and travellers. Legal withholding rule required.
5. Standards-based credential profile, closing ADR-009 (F4, F5, F6). [R] P1, decision now. Recommend HAIP: OpenID4VCI issuance, OpenID4VP presentation, SD-JWT VC for remote, mdoc for proximity, Token Status List for status. Rationale: convergence of EUDI and HAIP; avoids a proprietary wallet lock-in.
6. Source-document revocation propagation (F3). [R] P1. Rationale: ICAO principle 7 equivalent; closes a gap where a revoked passport still backs a live authorisation.
7. Holder binding (F12). [R] P1. Rationale: stops credential copying; required for meaningful remote presentation.
8. Signed trust list publication (F7). [R] P1. Rationale: verifiers and offline checks need it; each country controls its own entries.
9. Arrival readiness package with time-boxed biometric release (F14). [R] P2, destination-optional. Rationale: real speed benefit proven in Finland and Aruba; it is a biometric disclosure and must stay under destination law and consent.
10. Airline minimal verification (F15). [R] P2, coordinate with stream 2. Rationale: boarding friction is where travellers feel value; content must stay minimal.
11. Barcode fallback (F16). [R] P2. Rationale: covers no-wallet travellers and offline verifiers.
12. National eID as identity evidence (F17). [R] P2, after ADR-020 deferral is lifted.
13. Assisted enrolment channel (F18). [R] P1 as a workflow step type; no new engine feature expected.
14. Renewal continuation rule (F19). [R] P2, destination-configurable.
15. Conformance profile and test suite (F21). [R] P2. Rationale: needed once more than two countries or third-party wallets join.

Rejected or watch only: F22 and F23 (watch), F24 and F25 (reject), F20 accepted only in the constrained form described.

## 6. Open product decision raised by this research

- [TC] The SRS says VNTI SHOULD support "a mobile wallet" (FR-CRE-008) without saying whose. Options: (a) VNTI builds and operates its own wallet app; (b) VNTI issues only to standards-conformant third-party wallets (EUDI, national, platform wallets); (c) both, with a VNTI reference wallet for travellers who have none. [R] Option (c), with (b) as the architecture: issue by standard protocol so any conformant wallet works, and ship a thin reference wallet only for the pilot. Building a certified high-assurance wallet is a separate product with its own security certification burden. This is Ahmad's decision.

## 7. Limitations of this research

- Primary sources for several deployments (Aruba go-live, KTDI outcome, EU 2024/670 legislative status, OpenID4VCI final date, ICAO PKD participant count) could not be retrieved or did not state the fact; these are marked [U].
- Vendor statements (SITA, Apple) are reported as vendor claims.
- Singapore, Australia and other national wallet or trusted traveller schemes were not covered in depth because of time; they are unlikely to change the ranking, but this is an [A].
- No legal analysis was performed; data protection conclusions are engineering conclusions only.
