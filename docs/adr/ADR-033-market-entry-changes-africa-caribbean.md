# ADR-033: Market entry changes and Caribbean demo countries

Status: Accepted for implementation (15 December 2026). Ahmad approved R1 to R5 and D1 ("Approve R1-R5 and D1", 09:48 UTC, decision card in the market research thread). At 09:56 and 09:58 UTC he replaced the demo countries: start with the eight Caribbean target countries, not Saudi Arabia and the UAE, and not Ghana or Nigeria. The design choices below are overturnable assumptions (hand-over A72 to A80).
Date: 15 December 2026
Source list: `docs/research/product-impact-of-market-research.md` (master docs)
SRS: v1.8

## Context

The market assessment (Africa and the Caribbean) found five product gaps. The ECOWAS and East African corridors travel on national ID cards. Ghana, Nigeria, South Africa and Kenya already run their own ETA or eVisa, so VNTI must extend it, not compete with it. No API/PNR law covers a voluntary facilitation scheme, so each country needs a recorded legal basis. Where visas are already waived, the product is a vetted-traveller lane, not pre-clearance. Bloc membership does not guarantee lane access, so each country decides which members' travellers it admits.

## Decisions

### R1. National ID card as a travel document (P1)

1. The national identity card (`ID`) becomes a travel document type. The passport stays the document of identity verification (KYC at activation), as today.
2. A product lists the travel documents it accepts: `travelDocuments`, default `["P"]`. Allowed values are the deployment's travel-document types.
3. When applying, the traveller chooses, per destination, which active travel document carries the application (`travelDocument`, default `P`). The application, the authorisation, the credential and the border record bind to that document. A destination that does not accept the type refuses it before submission.
4. MRZ: `Vnti.Mrtd` reads the TD1 format (three lines of 30, Doc 9303 Part 5) as well as TD3, and DG1 binding in Passive Authentication accepts a TD1 MRZ. Chip reading of an ID card is used only where the card follows Doc 9303. Whether the ECOWAS card does is unverified (A72).

### R2. Link to the destination's national ETA or eVisa (P1)

1. A product may declare `nationalAuthorisation: "linked"`. On grant, the node registers the authorisation in the destination's national system through a new port, `INationalAuthorisationProvider`. The call is part of the country's integration project. The national reference is stored on the authorisation and returned in verification and in the credential.
2. VNTI never issues a second visa for a linked product. The national system's record is the legal authorisation; VNTI's record and credential reference it.
3. Revocation both ways:
   - A VNTI revocation (or suspension) is pushed to the national system.
   - The national system notifies the node through a signed callback (HMAC, as for payments), and the node revokes its authorisation with reason `national-system`.
4. A failed registration does not lose the grant. The authorisation keeps its status (Active) and carries a national sync state: `NationalLinked`, `NationalReference`, a revision, the synced revision, the next due time, attempts and the last error. The scheduled job (`national registration` pass of the node jobs worker) retries with the border write-back backoff (up to 6 hours). Verification answers `pending-national` until the national reference exists (A73). A separate status was not added: every other rule (expiry, revocation, reconsideration) keeps working on the one status.
5. The national callback is `POST /national/v1/revocations`, signed with the node's webhook secret under the prefix `national.` (same header as the payment and movement feeds). It maps `revoked` or `suspended` onto the authorisation with actor `national-system`.

### R3. Legal-basis register as a go-live gate (P0)

1. Each node records the legal instruments in its configuration (`Node:LegalBasis`):
   - traveller enrolment;
   - retention;
   - cross-border transfer;
   - for each other member country, the data exchange.
2. A node refuses to publish a product while enrolment, retention or cross-border transfer is empty, or while any member in its member list has no exchange instrument.
3. Intake refuses an application from a home service whose country has no exchange instrument.
4. The register is shown to the country's administrators. In development it is filled with values marked synthetic (A74).

### R4. Lane enrolment without a visa effect (P1)

1. A product has a kind: `authorisation` (default, today's behaviour) or `laneEnrolment`.
   - A lane enrolment grants lane entitlement only. It must have `benefits.fastTrackLanes: true`.
   - The credential carries `visa_effect: false`, and verification and the traveller's card say "no visa effect".
2. A lanes-only country (FR-PRG-006) may offer lane enrolment products and takes applications only for them (A75).

### R5. Which other members' travellers get lanes (P1)

1. Each country lists, in its programme, the member countries whose lane credentials it admits to its own lanes: `laneRecognition`, one-directional, never implied by bloc membership. The list is published in the country profile.
2. At a border of country X, a wallet presentation of a credential issued by country Y is accepted for lanes only when all of the following hold:
   - Y is in X's recognition list;
   - the credential carries `fast_track: true`;
   - it verifies against Y's credential CA in X's trust material;
   - its status, read from Y's published status list, is valid.
3. The answer is `lane-recognised` with the issuing country. It never means authorised to enter X (A76).
4. Other answers: `not-recognised` (Y not in the list, no trust material for Y, or no issuer), `not-lane-eligible` (verified but no `fast_track`, or the status is not valid), `status-unavailable` (Y's status list could not be read; the officer decides). Each check is audited with target type `foreign-credential`.
5. The node's own credentials also answer `lane-enrolment` (valid lane enrolment, no visa effect) and `pending-national` (linked product not yet registered). Where a traveller holds both an authorisation with visa effect and a lane enrolment, the authorisation is the answer.

### D1. Demo countries: the Caribbean

The demo and starting countries are the eight Caribbean targets. Only names, ISO codes and currencies are real; every product, fee, legal citation and person is synthetic. No government names beyond the country name, no logos or seals.

1. Saudi Arabia and the UAE are replaced everywhere, tests included: SA becomes Jamaica (JM, JAM, JMD) and AE becomes Trinidad and Tobago (TT, TTO, TTD). The integration test stack runs JM and TT.
2. Barbados (BB, BRB, BBD) is the third country of the default local stack and of the Helm pilot values, as a lanes-only member.
3. Guyana, Bahamas, Haiti, Suriname and Belize have their Business project, seed product, fee schedule and compose services, under the compose profile `caribbean-all` (A77).
4. Each country has its own `Platform/Business/Vnti.Business.<CC>` project (ADR-032). The country list lives in `Vnti.DevSetup/DemoCountries.cs`, which the dev secrets tool, the env files, the test stack and the architecture test read.

| Country | Participation | Demo product | Travel documents | National link | Lane recognition | Stack |
|---|---|---|---|---|---|---|
| Jamaica | Full | JM-VISIT-MULTI, fast-track lanes | Passport | No | TT, BB | Default |
| Trinidad and Tobago | Full | TT-VISIT-30 | Passport | No | JM, BB | Default |
| Barbados | Lanes only | BB-LANES lane enrolment | Passport, ID card | No | JM, TT | Default |
| Guyana | Full | GY-VISIT-30 | Passport, ID card | Linked (simulated national eVisa) | none | caribbean-all |
| Suriname | Full | SR-VISIT-30 | Passport, ID card | No | none | caribbean-all |
| Bahamas, Haiti, Belize | Full | <CC>-VISIT-30 | Passport | No | none | caribbean-all |

The market assessment rated Haiti and Suriname not viable in the near term; they are in the demo because Ahmad asked for all eight. The demo legal registers are marked SYNTHETIC and list an exchange instrument for every other member present, so demo publication works.

## Consequences

- Document choice per application adds a field to the submission and the package. Older clients default to the passport.
- Linked products depend on the national system for the final state; the national sync state and retries keep VNTI consistent.
- The default local stack grows to three countries (19 compose services); `--profile caribbean-all` runs all eight (44 services).
- A country cannot go live without its legal register, which also blocks demo publication until the synthetic register is filled.
- Lane recognition makes countries verify each other's credentials. It relies on the member lists (ADR-032) and on each country's credential CA being in the trust material.
