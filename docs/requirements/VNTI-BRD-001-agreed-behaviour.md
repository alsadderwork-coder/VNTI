# VNTI-BRD-001: Agreed Product Behaviour (BRD and functional specification)

| Item | Value |
|---|---|
| Version | 0.34 (draft, grows page by page) |
| Date | 31 December 2026 |
| Owner | Ahmad (product owner) |
| Audience | Testers, developers writing end-to-end and integration tests, reviewers |
| Baseline | Code on `trunk` after PR 37; `docs/VNTI-SRS-001.md` (v3.x) stays the master requirements baseline |

## 0. How to use this document

- This document describes what the product does **as agreed with the product owner**, page by page, in testable form. It does not replace the SRS: each rule points to its SRS clause or ADR where one exists.
- Every rule and test carries a status:
  - **BUILT**: on trunk, verified against the code when this section was written.
  - **PLANNED**: agreed in the walkthrough, listed in `plans/walkthrough-planned-changes.md`, not built yet. Tests for it are expected to FAIL until the plan PR merges.
  - **BUILT IN PR 41**: built on the plan PR (https://github.com/alsadderwork-coder/VNTI/pull/41, ADR-063); becomes BUILT when it merges. Where an automated test exists it is named.
  - **IN PROGRESS**: agreed and being built in another PR (named).
  - **PROPOSED**: recommended, not yet agreed by the product owner.
- IDs: `BR-<area>-nn` business rule, `FR-<area>-nn` functional behaviour, `TS-<area>-nn` test scenario. Areas: AUTH (sign-in), START (choose nationality), REG (register), PRF (profile), DEC (decisions), more added per page.
- Test type per scenario: **E2E** (through the portal in a browser), **INT** (API level, integration test against the stack), or both.

## 1. Product in one page

VNTI lets a traveller hold one verified identity profile and request pre-clearance from several participating (member) countries with one application. Each country decides independently.

Actors:

| Actor | Where they work | Notes |
|---|---|---|
| Traveller | Traveller portal of the country that hosts their profile; mobile app | One profile, one active application at a time (ADR-051) |
| Officer / reviewer / country admin | Government portal of their own country | One staff account per person, per country (ADR-052) |
| Member country | Its own deployment: home service (profiles), node (cases), integration hosts | Countries talk only through integration hosts, with grants (ADR-047) |

Core agreed principles (tests must never contradict these):

- **BR-CORE-01** Each country is a separate deployment with its own staff accounts, database and token signing key. A staff account of one country never works in another country's portal. (ADR-031, ADR-052) BUILT.
- **BR-CORE-02** A traveller's profile is held by exactly one member country: their own country if it is a member; otherwise a member they choose that accepts non-members (ADR-051). BUILT. Residency variant: IN PROGRESS (PR B, see 3.4).
- **BR-CORE-03** No country sees another country's decision reasoning; no network-wide "safe traveller" status exists.
- **BR-CORE-05** Target state: travellers use only the mobile app; the traveller web portal becomes an informative website. A smartphone is mandatory for travellers; Android first, iOS later. PLANNED as the last step (plan item 10), after the product owner tests the app. Until then the web portal sections in this document stay valid.
- **BR-CORE-06** Two levels: a pre-clearance (once, 365 days, multiple entry; no purpose, trip dates, stay length or funds questions: all asked at Get clearance) and a per-trip "Get clearance" inside a per-country window before departure (identity re-check, trip form, destination trip workflow with optional auto-grant; no answer in time never becomes a refusal). BUILT IN PR 41 (plan item 14), agreed 18 Dec 10:39Z.
- **BR-CORE-07** A member country's citizen never selects their own country as a destination: it approves first automatically (home approval). A non-member's hosting country is always included and decides first. BUILT for the decision order; the own country is no longer offered: BUILT IN PR 41 (plan item 16).
- **BR-CORE-04** Production: the government portal is reachable only from the country's internal network or VPN; only the traveller portal and integration hosts are public. AGREED by the product owner 18 Dec 07:49Z. BUILT IN PR 41 (plan item 4): the Helm chart publishes the government portal only through an internal ingress class or Gateway (`internalIngress`); local clusters and the hosted demo stay public (assumption A278).
- **BR-CORE-08** The mobile app and the traveller web portal have the same flow, fields and checks. A change to one is made in the other in the same pull request, or the pull request says why not. AGREED by the product owner 25 Dec 05:53Z. READY TO TEST (ADR-079).
- **BR-CORE-09** One application fee, paid to the country that holds the profile. All member countries are ticked at first and the traveller may untick; other countries charge nothing for the application. A country that needs an entry right for the nationality sells it when the traveller plans a trip, after the trip's identity check. BUILT (ADR-074, ADR-087).

## 2. Sign-in (traveller and government portals)

### 2.1 Business rules

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-AUTH-01 | A traveller signs in only on the portal of the country that holds their profile | BUILT | ADR-031 |
| BR-AUTH-02 | A staff member signs in only on their own country's government portal | BUILT | ADR-052 |
| BR-AUTH-03 | A traveller is told why the sign-in failed: the e-mail is not registered in this country (with "Create account" and "Change country"), the password is not correct (with "Forgot password?"), or the account is locked and until when. Staff get one general answer. "Forgot password" never tells whether an account exists (amended 30 Dec 2026) | READY TO TEST | SRS v3.35 FR-APP-120, ADR-096 |
| BR-AUTH-04 | Repeated failures lock the account temporarily | BUILT | FR-ID-002 |
| BR-AUTH-05 | Staff sign-in obeys the staff member's access rules (allowed networks, access period) | BUILT | ADR-055 |
| BR-AUTH-06 | A user who forgot the password can reset it without an administrator | BUILT IN PR 41 (plan item 1) | |
| BR-AUTH-07 | MFA at sign-in | NOT PLANNED YET (open item) | FR-ID-002 |
| BR-AUTH-08 | Every password field can show the password | READY TO TEST | SRS v3.25 FR-APP-072 |
| BR-AUTH-09 | Signed out, only the public pages are in the menu. Before the first application: the guided application, member countries, Your data, language and sign out. The service decides this, not the browser or the phone | READY TO TEST | SRS v3.25 FR-APP-071 |
| BR-AUTH-10 | Web and app: "Remember me", off by default. On: 30 days since the last use. Off: 12 hours, on the web until the browser is closed. Not for staff | READY TO TEST | SRS v3.35 FR-APP-121 |
| BR-AUTH-11 | App: open with fingerprint, face or the phone's screen lock. Offered after a sign-in, switch in Settings, asked at the start and after 5 minutes in the background. A changed fingerprint or face or a removed screen lock asks for the password. Android 11 or newer | READY TO TEST | SRS v3.35 FR-APP-122 |
| BR-AUTH-12 | Web and app: sign-in and registration show the chosen country's name and colours, and "Change country"; the app keeps the typed name and e-mail | READY TO TEST | ADR-096 |

### 2.2 Functional behaviour

| ID | Behaviour | Status |
|---|---|---|
| FR-AUTH-01 | Form: email + password, both required. Traveller: link "No account yet? Create one" to `/start`. Government: link to `/accept-invitation` for invited staff | BUILT |
| FR-AUTH-02 | Traveller success: go to the page requested before sign-in (`next`, same-site only) else `/applications`. Government success: go to `/` | BUILT |
| FR-AUTH-03 | Credentials checked by the country's own API: traveller portal -> home service `POST /auth/v1/login`; government portal -> node `POST /auth/v1/login` | BUILT |
| FR-AUTH-04 | Refused when: unknown email, wrong account kind (traveller on staff portal or the reverse), inactive account, wrong password, email not verified, locked account, staff access rule refuses | BUILT |
| FR-AUTH-05 | Staff: unknown account and wrong password return the same message, and take comparable time. Travellers: codes `not-registered`, `wrong-password`, `locked` (with the time). At most 5 tries a minute with unknown addresses from one internet address | READY TO TEST |
| FR-AUTH-06 | 5 consecutive wrong passwords lock the account for 15 minutes; the counter resets on a successful sign-in | BUILT |
| FR-AUTH-07 | Rate limit per client IP: 20 sign-in calls per minute (setting `Security:SignInPerMinute`); above it HTTP 429 and "Too many attempts" | BUILT |
| FR-AUTH-08 | Government portal refuses an account whose country differs from the portal's country (HTTP 403, "belongs to X") | BUILT |
| FR-AUTH-09 | Tokens stored only in httpOnly cookies, never readable by page scripts | BUILT |
| FR-AUTH-10 | "Test users" panel (click to fill) shown only on the local Docker stack; never in a production build unless `VNTI_ALLOW_TEST_USERS=true` | BUILT |
| FR-AUTH-11 | After email confirmation the traveller lands on login with "Email confirmed. You can sign in now." | BUILT |
| FR-AUTH-12 | Forgot password: request by email, single-use 8-character code valid 30 minutes and voided after five wrong attempts, new password must meet the password policy, all sessions ended after reset, same response whether or not the email exists | BUILT IN PR 41 (plan item 1) |

### 2.3 Test scenarios

| ID | Type | Given / When / Then | Status |
|---|---|---|---|
| TS-AUTH-01 | E2E | Given traveller demo01 of JM, when they sign in on the JM traveller portal with correct credentials, then they land on `/applications` | BUILT |
| TS-AUTH-02 | E2E | Given a signed-out user opens `/profile`, when they sign in, then they return to `/profile` | BUILT |
| TS-AUTH-03 | E2E+INT | Staff: wrong password and unknown email give the identical message. Traveller: each has its own; test PasswordResetTests | BUILT |
| TS-AUTH-04 | INT | 5 wrong passwords, then the correct one: refused as locked; after 15 minutes (clock moved) correct password works | BUILT |
| TS-AUTH-05 | INT | 21 sign-in calls within one minute from one IP: the 21st gets HTTP 429 | BUILT |
| TS-AUTH-06 | E2E | JM officer signs in on the TT government portal: refused (no account in TT) | BUILT |
| TS-AUTH-07 | INT | A JM-signed token is presented to the TT node API: HTTP 401 | BUILT (inferred from per-country signing keys; this test confirms it) |
| TS-AUTH-08 | INT | Traveller credentials on the government portal: refused | BUILT |
| TS-AUTH-09 | E2E | Unverified traveller email: refused until the code is confirmed | BUILT |
| TS-AUTH-10 | INT | Staff account with an allowed-network rule signs in from outside that network: refused | BUILT |
| TS-AUTH-11 | E2E | Production build without the override shows no Test users panel | BUILT |
| TS-AUTH-12 | E2E | Forgot password end to end (request, code from simulator mailbox, new password, old password refused) | BUILT IN PR 41 (plan item 1); INT test PasswordResetTests |
| TS-AUTH-13 | INT | A remembered sign-in lasts 30 days and stays so after a renewal; without the box 12 hours; test PasswordResetTests | BUILT |
| TS-AUTH-14 | DEVICE | Unlock with a fingerprint; after 5 minutes in the background it is asked again; add a fingerprint in the phone's settings: the app asks for the password | READY TO TEST |

## 3. Choose your nationality (`/start` and the traveller home page)

### 3.1 Business rules

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-START-01 | Every sign-up starts by choosing a nationality, before an account exists | BUILT | ADR-051 |
| BR-START-02 | A citizen of a member country registers with their own country only | BUILT | ADR-051 |
| BR-START-03 | A citizen of a non-member chooses a member that accepts non-members; that country hosts the profile, joins every application and decides first; others receive the application only after it approves | BUILT | ADR-049, ADR-051 |
| BR-START-04 | Whether a member accepts non-member citizens is that country's own setting | BUILT | ADR-051 |
| BR-START-05 | Nationality is checked at account creation, not later at profile save | BUILT IN PR 41 (plan item 2) | |
| BR-START-06 | Non-member with residency in a member country: the residency country hosts and decides first; without residency: first visited country, status "partially verified" until first entry is confirmed in person | IN PROGRESS (PR B) | Agreed 18 Dec 06:58Z |

### 3.2 Functional behaviour

| ID | Behaviour | Status |
|---|---|---|
| FR-START-01 | List shows every FULL member that has a nationality code, with that code; lanes-only members are excluded; list read live from published country profiles | BUILT |
| FR-START-02 | Choosing a member country redirects to that country's own traveller portal `/register` (same portal if it is this country) | BUILT |
| FR-START-03 | If that country has not published a portal address, a notice is shown and no redirect happens | BUILT |
| FR-START-04 | "Another country" shows only members accepting non-members, each linking to its `/register` | BUILT |
| FR-START-05 | If none accepts non-members, the page says so and offers no way forward | BUILT |
| FR-START-06 | A signed-in user opening `/start` is sent to `/`; opening `/` is sent to `/applications` | BUILT |
| FR-START-07 | A member citizen registering on another member's home service is refused at profile save ("register with your own country's traveller service") | BUILT (to be moved earlier by plan item 2) |

### 3.3 Test scenarios

| ID | Type | Given / When / Then | Status |
|---|---|---|---|
| TS-START-01 | E2E | Default stack (JM, TT, BB, JO): the list shows exactly the full members with their codes, plus "Another country" | BUILT |
| TS-START-02 | E2E | On the TT portal choose Jamaica: redirected to the JM portal `/register` | BUILT |
| TS-START-03 | E2E | Choose "Another country": only members with "accepts non-members" on are listed | BUILT |
| TS-START-04 | INT+E2E | Turn "accepts non-members" off in every member: "No member country accepts..." shown | BUILT |
| TS-START-05 | E2E | Signed-in traveller opens `/start`: redirected | BUILT |
| TS-START-06 | INT | A JAM national registers on the TT home service: refused at profile save today | BUILT |
| TS-START-07 | INT+E2E | Same as TS-START-06 after plan item 2: refused at account creation and pointed to the JM portal | BUILT IN PR 41 (plan item 2) |
| TS-START-08 | E2E | Syrian (non-member) with JM residency: JM hosts and decides first | IN PROGRESS (PR B) |

### 3.4 Known weaknesses (open)

- Today the nationality picked on this page is not checked until profile save (fixed by plan item 2).

## 4. Create your account (`/register`) and confirm email (`/verify-email`)

### 4.1 Business rules

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-REG-01 | The account is created on the portal of the country that will hold the profile; the page states that country and links back to `/start` | BUILT | ADR-051 |
| BR-REG-02 | An account cannot sign in until its email is confirmed | BUILT | FR-ID-001 |
| BR-REG-03 | One account per email address per country. The same email MAY be used in another country (each country is a separate deployment). AGREED 18 Dec 08:05Z | BUILT | ADR-031 |
| BR-REG-06 | A non-member citizen may hold profiles in more than one hosting country; there is no check between countries. Accepted risk: a person refused by one country can apply again through another host; each destination still decides on its own (AGREED 18 Dec 08:05Z, option 1) | BUILT | ADR-031 |
| BR-REG-07 | Every destination matches each incoming application against its own past applications and decisions (same document or identity, whichever home sent it) and shows prior refusals to the officer | BUILT IN PR 41 (plan item 5) | |
| BR-REG-04 | Nationality is asked and checked here, before the account exists | BUILT IN PR 41 (plan item 2) | |
| BR-REG-05 | Withdrawn 30 Dec 2026: registration says that the address already has an account, as the sign-in says that it has none (BR-AUTH-03) | WITHDRAWN | ADR-096 |
| BR-REG-08 | Travellers: 8 to 128 characters with upper case, lower case, a number and a symbol. TEMPORARY: 15 again before deployment (O57). Staff: 15 to 128 | READY TO TEST | Product owner 25 Dec, FR-APP-073 |
| BR-REG-09 | "Name as written in passport" is required at registration and fills the profile, where it can be changed. The chip has precedence | READY TO TEST | SRS v3.35 FR-APP-123 |

### 4.2 Functional behaviour

| ID | Behaviour | Status |
|---|---|---|
| FR-REG-01 | Form: name (optional; email used if empty), email (required), password (required). Text "Your profile will be kept by {country}. Not your country? Choose your nationality" | BUILT |
| FR-REG-02 | Password policy of BR-REG-08, checked on the page (each missing part named under the field) and by the API; the password is typed twice | READY TO TEST |
| FR-REG-03 | Email must contain "@" and be at most 254 characters; stored lower-cased/normalised | BUILT |
| FR-REG-04 | Email already registered in this country: HTTP 409 "an account with this email already exists" shown on the page | BUILT |
| FR-REG-05 | On success: traveller record created with the page language, 6-digit code sent by email (simulator mailbox locally), user taken to `/verify-email` | BUILT |
| FR-REG-06 | Code valid 30 minutes; stored only as a hash; compared in constant time | BUILT |
| FR-REG-07 | 5 wrong or expired code entries cancel the code; the user must press "Send a new code" | BUILT |
| FR-REG-08 | "Send a new code" issues a fresh code only for an unconfirmed account; same response for any email | BUILT |
| FR-REG-09 | Correct code: email confirmed, user sent to `/login` with "Email confirmed" and the email pre-filled | BUILT |
| FR-REG-10 | All register/verify/resend calls share the sign-in rate limit (20 per minute per IP) | BUILT |

### 4.3 Test scenarios

| ID | Type | Given / When / Then | Status |
|---|---|---|---|
| TS-REG-01 | E2E, App | New email, password of 8 characters with all four kinds: account created, code arrives in the simulator mailbox, code confirms, sign-in with "Email confirmed", then the guided application opens | READY TO TEST |
| TS-REG-02 | E2E, App, INT | 7 characters, or 8 without a symbol: refused with the reason under the field; 129 characters: refused by API; staff with 14 characters: refused | READY TO TEST |
| TS-REG-03 | E2E | Sign in before confirming: refused | BUILT |
| TS-REG-04 | INT | Code entered after 30 minutes (clock moved): refused | BUILT |
| TS-REG-05 | INT | 5 wrong codes, then the right one: refused; after resend, the new code works | BUILT |
| TS-REG-06 | INT | Register an email that exists: today HTTP 409 with "already exists" | BUILT |
| TS-REG-07 | INT | Withdrawn with BR-REG-05 | WITHDRAWN |
| TS-REG-08 | E2E | JAM national on the TT portal register page: refused and pointed to JM | BUILT IN PR 41 (plan item 2) |
| TS-REG-10 | INT | Same email registers in JM and in TT: both succeed | BUILT |
| TS-REG-11 | INT+E2E | Syrian refused by JM through the TT host registers in BB and applies to JM again: JM officer sees "previously refused on <date>" | BUILT IN PR 41 (plan item 5); INT test OwnHistoryTests |
| TS-REG-09 | E2E | Register page in Arabic: the code email arrives in Arabic | BUILT (inferred from language passed at registration; confirm in test) |
| TS-REG-12 | E2E, App | Sign in, delete the session (or wait 12 hours), open the home page: no signed-in menu. Open Profile signed out, then sign in: Profile opens (the guided application, when none was sent yet) | READY TO TEST |

## 5. Traveller profile (`/profile`)

The profile is the reusable identity held by the hosting country's home service. No application can be made until it is Active.

### 5.1 Profile status (business flow)

| Status | Meaning | Next |
|---|---|---|
| Incomplete | Account exists; details or passport missing | Add personal details + travel document |
| IdentityPending | Details and document present, identity not yet verified | Verify identity |
| Active | Identity verified, no duplicate | Can apply |
| CorrectionRequired | A KYC/chip check failed | Fix details/document, verify again |
| DuplicateReview | Same identity (name, date of birth, nationality) already exists in THIS country | Profile reviewer in the government portal resolves |
| ContinuityReview | New passport or name/nationality change on an Active profile | Profile reviewer resolves |
| DocumentReview | A passport without a chip passed the live face check | Profile reviewer accepts, asks for a new picture or refuses (BR-PRF-37) |
| Suspended | Held by the country | Staff action |

### 5.2 Business rules

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-PRF-01 | One profile per account; its details and documents are reused for every application, added country and renewal, its identity check is not (BR-PRF-62) | BUILT | ADR-051, ADR-086 |
| BR-PRF-02 | Identity is verified once by the hosting country (document authenticity, chip Passive Authentication by VNTI itself, liveness + face match by the KYC provider) | BUILT | FR-ID-015, ADR-030 |
| BR-PRF-03 | Duplicate check is exact identity match inside this country only, never biometric search, never across countries | BUILT | FR-ID-012, ADR-031 |
| BR-PRF-04 | A new passport on an Active profile is a continuity check; the profile is not silently replaced | BUILT | FR-ID-011 |
| BR-PRF-05 | Financial documents, employer, address/phone stay in the vault; a destination receives only what its service asks for, only when the traveller applies. Employer, address and phone always go to the home country (BR-PRF-84) | BUILT | ADR-013, ADR-028, ADR-051, ADR-097 |
| BR-PRF-06 | Home-country attestation is optional; each destination decides whether it needs it | BUILT | ADR-028 |
| BR-PRF-07 | Personal details (name, date of birth, nationality) are taken from the passport chip/MRZ and VNTI compares them with what the traveller typed | BUILT IN PR 41 (plan item 6) | |
| BR-PRF-09 | Chip Passive Authentication runs on the server only (home service, then again at each destination with its own CSCA trust material); the phone only reads and sends SOD + DG1 (and DG2 with a real identity check, ADR-075) and never decides | BUILT | FR-ID-015, ADR-057 |
| BR-PRF-10 | A passport without a chip is not refused: an officer checks it (BR-PRF-37); each country's rules decide | BUILT; officer step READY TO TEST | FR-ID-015, ADR-079 |
| BR-PRF-11 | The officer sees the chip status, the evidence list and the destination's own re-verification result on the case | BUILT | |
| BR-PRF-12 | Clone detection verified on the server: the home service is the chip terminal (Active Authentication and/or Chip Authentication), the phone only relays NFC commands | BUILT IN PR 41 (plan item 7) | ICAO Doc 9303 Part 11 |
| BR-PRF-13 | Per-country setting "chip passport required" in the government portal Settings page; default off | BUILT IN PR 41 (plan item 8) | |
| BR-PRF-14 | The data page MRZ can be read by OCR on the device (camera or uploaded photo) to fill the passport fields; OCR output is convenience, never proof: the server re-checks check digits and records "MRZ read, no chip" as low-assurance evidence visible to the officer | Android camera and gallery scan, server re-check and officer display BUILT IN PR 41 (plan item 9); iOS waits for the iOS build (O16); no web OCR (item 10) | |
| BR-PRF-15 | Destination screening covers every name the destination received (main, native-script, alias, previous), each hit labelled with the name variant that matched | BUILT IN PR 41 (plan item 11) | |
| BR-PRF-16 | A destination receives the document TYPE its service asks for (e.g. bank statement), not just the latest upload; deleted documents and their issues stay in the hosting country's audit | BUILT IN PR 41 (plan item 12) | |
| BR-PRF-17 | A document is sent to a destination only if: the destination asks for its type, the hosting country has not blocked that type for that destination, and the traveller consents | BUILT IN PR 41 (plan item 12) | ADR-049 |
| BR-PRF-18 | Hosting-country sharing setting is exceptions only ("do not send type X to country Y"); default is send | BUILT IN PR 41 (plan item 12) | |
| BR-PRF-19 | A required type blocked by the hosting country does not stop the application: traveller warned before payment; officer sees "withheld by the hosting country" and decides | BUILT IN PR 41 (plan item 12) | |
| BR-PRF-20 | Financial documents are sent to the destination as files by default, together with the extracted figures and issues (product owner decision 18 Dec 09:59Z; replaces the earlier figures-only rule of ADR-013 and CLAUDE.md section 4) | BUILT IN PR 41 (plan item 12) | ADR-063 |
| BR-PRF-21 | Profile input rules: nationality fixed by the portal for a member's citizen; no non-member radio boxes (derived); expiry after today and per-country minimum remaining validity at apply; date of birth not in the future (and not before 1900); per-country minimum age, default 18, at apply; no transliteration scheme; upload-only financial proof; employer role from a list, employer country from all world countries, no registration number; every country field is a drop-down marked member-only or world; phone = country code drop-down + number validated for that country; shadcn date pickers | BUILT IN PR 41 (plan item 15) | |
| BR-PRF-22 | All documents are collected on the profile (union of every member's required types, tagged by country); the apply page never asks for documents; a document missing for a selected country blocks submission with a link to the profile | BUILT IN PR 41 (plan item 17) | ADR-049 |
| BR-PRF-23 | Profile creation is one guided flow: details + passport, then choose countries, then only the items those countries ask for, then identity verification, then review, consent, payment and one submission. Until submitted, everything else is blocked except save-and-resume, language, sign out, help, "Your data" | BUILT IN PR 41 (plan item 18) | |
| BR-PRF-24 | One passport belongs to one profile in a home country: same number with the same issuing country or the same nationality is refused with "this passport is already registered" | READY TO TEST | SRS v3.22 FR-APP-053 |
| BR-PRF-25 | The documents step says only required or optional, never which country asks; going back keeps every typed value; uploaded files open in a viewer | READY TO TEST | SRS v3.22 FR-APP-054 to 056 |
| BR-PRF-26 | Home and destination officers see the passport photo, the identity check photo and each trip's selfie; the consent says so | READY TO TEST | SRS v3.22 FR-APP-057, ADR-076 |
| BR-PRF-27 | Trip clearance can be asked for a departure within 7 days, unless the country sets another window | READY TO TEST | SRS v3.22 FR-APP-058 |
| BR-PRF-28 | A failed identity check names the check that failed and what to do; it never says which personal detail differs | READY TO TEST | SRS v3.23 FR-APP-059, ADR-077 |
| BR-PRF-29 | One passport: corrected or removed until the identity check passes, afterwards "Change passport" needs a new check; earlier passports only as history on the profile page | READY TO TEST | SRS v3.23 FR-APP-060 |
| BR-PRF-30 | A waiting screen with the VNTI mark covers the page while the system works; no press or key gets through | READY TO TEST | SRS v3.23 FR-APP-061 |
| BR-PRF-31 | An error label disappears when its field is corrected or its file uploaded | READY TO TEST | SRS v3.23 FR-APP-062 |
| BR-PRF-32 | The portal wears its country's colours; a service page those of the destination | READY TO TEST | SRS v3.23 FR-APP-063 |
| BR-PRF-33 | App: the first screen asks for the nationality; Login and Create account open only after it is selected; Create account has only "Send me a code" | READY TO TEST | SRS v3.24 FR-APP-064 |
| BR-PRF-34 | App: required fields have a red star and their error below; it goes when the field is corrected | READY TO TEST | SRS v3.24 FR-APP-066 |
| BR-PRF-35 | App: a screen that cannot load shows the reason and Try again; typed values stay; being offline does not sign out | READY TO TEST | SRS v3.24 FR-APP-067, FR-APP-069 |
| BR-PRF-36 | App: a waiting screen covers the app during a request; animated opening on start | READY TO TEST | SRS v3.24 FR-APP-065, FR-APP-068 |
| BR-PRF-37 | A passport without a chip: the traveller says so, adds a picture of the photo page (JPEG or PNG, up to 3 MB) and passes the live face check; then an officer of the country that holds the profile accepts, asks for a new picture or refuses, with a note. Until then the profile is "Under review" and nothing can be sent | READY TO TEST | SRS v3.25 FR-APP-074, ADR-079 |
| BR-PRF-38 | Destinations see "no chip, checked by an officer" and the face photos, never the picture of the passport page. A country that requires a chip still refuses | READY TO TEST | SRS v3.25 FR-APP-075 |
| BR-PRF-39 | App: the same five steps, applications, payment, trips with entry rights, card, Your data and profile as the web, in English and Arabic | READY TO TEST | SRS v3.25 FR-APP-070, 076, 077 |
| BR-PRF-40 | App: the colours of the traveller's country, as in the portal, from the moment the nationality is selected; a service page has those of the destination | READY TO TEST | SRS v3.26 FR-APP-078, ADR-080 |
| BR-PRF-41 | App: Potential countries opens from the first screen without signing in, with the portal's sections, filters, sources and warnings | READY TO TEST | SRS v3.26 FR-APP-079, ADR-080 |
| BR-PRF-42 | App: notices of the operator show above the first step, as on the portal's home page | READY TO TEST | SRS v3.27 FR-APP-080, ADR-080 |
| BR-PRF-43 | App: a granted country shows its authorisation number, validity and signed credential; the card shows its type and the codes of the countries that granted; the profile shows the two identity photos | READY TO TEST | SRS v3.27 FR-APP-081 |
| BR-PRF-44 | App: an entry right whose payment opens late goes to the payment page by itself; a service page shows the fees with expedited processing; Settings changes between light and dark | READY TO TEST | SRS v3.27 FR-APP-082, 083 |
| BR-PRF-45 | App: the first screen shows the operator's title, text, notices, steps and questions, as the portal's home page | READY TO TEST | SRS v3.28 FR-APP-084, ADR-081 |
| BR-PRF-46 | After the nationality, every page of the app shows the title that country set under Country settings, its name and its colours. The traveller portal shows the same title | READY TO TEST | SRS v3.28 FR-APP-085, ADR-081 |
| BR-PRF-47 | Web and app: "Order printed card" asks for the delivery address (filled in from the profile). Only once the card is issued and every country has decided. No card prints by itself | READY TO TEST | SRS v3.28 FR-APP-086, ADR-082 |
| BR-PRF-48 | App: "Add to Google Wallet" says what Google receives, then adds the card. Simulated until there is a Google issuer account | READY TO TEST | SRS v3.28 FR-APP-088, ADR-082 |
| BR-PRF-49 | App: reading the chip shows a moving picture of where to hold the passport, the step and a bar. No chip after 40 seconds, or a read longer than 60, ends with a message and "Try again" | READY TO TEST | SRS v3.29 FR-APP-089, FR-APP-090 |
| BR-PRF-50 | Web and app: a chip that did not pass is named as the cause, with what to do. The message shows once, directly after the check | READY TO TEST | SRS v3.29 FR-APP-091, FR-APP-092 |
| BR-PRF-51 | Web and app: after a passed identity check "Review and pay" opens; one button gives consent, submits and opens the payment | READY TO TEST | SRS v3.29 FR-APP-093 |
| BR-PRF-52 | App: the passport is read in the first step. The chip gives name, date of birth, nationality, number, issuing country and expiry date; it is not asked for again before the selfie | READY TO TEST | SRS v3.30 FR-APP-095, 097, ADR-083 |
| BR-PRF-53 | Web and app: one field "Name as written in passport"; the officer portal keeps surname and given names | READY TO TEST | SRS v3.30 FR-APP-096 |
| BR-PRF-54 | App: after a failed try to read the chip, a picture of the photo page can be sent instead; an officer decides and sees "Chip not read" | READY TO TEST | SRS v3.30 FR-APP-098 |
| BR-PRF-55 | Web and app: the photo found on the picture of the page is shown before the selfie (countries with the face service) | READY TO TEST | SRS v3.30 FR-APP-099 |
| BR-PRF-56 | App: the picture shows where this phone's antenna is; the phone vibrates when the chip is found or lost; another place is named every 10 seconds; the search ends after 40 seconds | READY TO TEST | SRS v3.30 FR-APP-100 |
| BR-PRF-57 | Web and app: an unpaid application is a draft: pay, change or discard. A new application replaces it. A payment that arrives after the discard: BR-PRF-59 | READY TO TEST | SRS v3.30 FR-APP-102 |
| BR-PRF-58 | App: view and delete of a file are icons. "Airline loyalty card" replaces "Proof of accommodation" | READY TO TEST | SRS v3.30 FR-APP-103, ADR-083 |
| BR-PRF-59 | Web and app: a payment that arrives after the discard opens the application again as paid. If there is another application by then, the discarded one stays closed. An e-mail says which | READY TO TEST (assumption A461) | SRS v3.31 FR-APP-105 |
| BR-PRF-60 | Web and app: fees are not refundable, and the page says so before each payment | READY TO TEST | SRS v3.31 FR-PAY-025 |
| BR-PRF-61 | Web and app: an application whose fee is due is never called submitted | READY TO TEST | SRS v3.31 FR-APP-104 |
| BR-PRF-62 | Web and app: a new application (also after a refusal or a discarded draft) and a renewal need a new chip read and face check; details and documents are filled in to confirm | READY TO TEST | SRS v3.32 FR-APP-106 |
| BR-PRF-63 | Web and app: the same application asks nothing twice; the traveller may press "Verify again"; adding a country needs no check | READY TO TEST | SRS v3.32 FR-APP-107 |
| BR-PRF-64 | Web and app: Applications shows one card per application with date, countries, status and waiting actions; approvals per country are inside | READY TO TEST | SRS v3.32 FR-APP-108 |
| BR-PRF-65 | Web and app, trip: details, identity check, payment only if an entry right is needed, clearance by itself. A failed check costs nothing | READY TO TEST | SRS v3.32 FR-APP-109, 110 |
| BR-PRF-66 | A waiting trip shows "Waiting for the entry right"; it ends with a reason when the right is refused or the departure passes; the next trip uses a request still under way | READY TO TEST | SRS v3.32 FR-APP-111 |
| BR-PRF-67 | App: Sign out at the end of My profile (in Settings before the first application), with a question first; the calendar's Cancel and OK are readable in light and dark | READY TO TEST | SRS v3.33 FR-APP-112, v3.32 FR-APP-113 |
| BR-PRF-68 | Web and app: "Does your passport have a chip?" is two pictures of a cover, with and without the symbol, and "I'm not sure", which tries the chip first | READY TO TEST | SRS v3.33 FR-APP-114 |
| BR-PRF-69 | App: the picture of the passport page is offered only after a failed chip read in this application | READY TO TEST | SRS v3.33 FR-APP-115 |
| BR-PRF-70 | App: "Scan to fill in the details" only fills in the fields; its picture stays on the phone | READY TO TEST | SRS v3.33 FR-APP-116 |
| BR-PRF-71 | Web and app: the page of an application shows each country once as a closed line, the home or primary country first; it is open when that country waits for the traveller | READY TO TEST | SRS v3.33 FR-APP-117 |
| BR-PRF-72 | Web and app: "Add to wallet" e-mails the code and opens the wallet in one step | READY TO TEST | SRS v3.33 FR-APP-118 |
| BR-PRF-73 | Web and app: no reason for an approval; the reason of a refusal only from countries that show it | READY TO TEST | SRS v3.33 FR-APP-119 |
| BR-PRF-74 | Web and app: Applications is the only place to start or extend an application: "New application" without an open one, "Add a country" on the open one, and a line when every member country is included. There is no Apply page in the menu | READY TO TEST | SRS v3.35 FR-APP-125 |
| BR-PRF-75 | Web and app: after an answer to a question the country's line closes and reads "Resubmitted". Question and answer can be read back, not changed; a second answer is refused. If sending fails the line stays open with what was typed | READY TO TEST | SRS v3.35 FR-OPS-064, FR-APP-129 |
| BR-PRF-76 | Web and app: a country that charges nothing shows no fee and no total; the application page does not show the technical name of the service | READY TO TEST | SRS v3.35 FR-APP-128 |
| BR-PRF-77 | Web and app: the card shows the holder's photo (chip, else live photo of the identity check) and stands at the top of My profile; pressing it opens the card page. Not in Google Wallet, not on the printed card | READY TO TEST | SRS v3.35 FR-APP-126 |
| BR-PRF-78 | Web and app: the trip form shows the passport of the approval, locked, with the required box "I will travel with this passport" and the link "My passport has changed". A passport that expires before the arrival day stops the form | READY TO TEST | SRS v3.35 FR-APP-127 |
| BR-PRF-79 | Web and app: a passport replaced after a clearance: the trip reads "Passport changed, ask again" | READY TO TEST | SRS v3.35 FR-APP-127 |
| BR-PRF-80 | Web and app: a trip with a finding reads "Being checked" until an officer decided. Without an answer by the arrival day it reads "No answer in time", which is not a refusal | READY TO TEST | SRS v3.35 FR-OPS-066 |
| BR-PRF-81 | Web and app: the traveller is told when a country suspends an approval (with the last day), makes it valid again or revokes it, by e-mail in English and Arabic and on the applications page. A coming trip then no longer reads "Clear" | READY TO TEST | SRS v3.35 FR-OPS-070 |
| BR-PRF-82 | App: "Show me how" on the chip step: four pictures, by itself the first time, offered again after a failed read; last place to try is the open photo page | READY TO TEST | SRS v3.35 FR-APP-124 |
| BR-PRF-83 | Web and app: before sending, the traveller agrees that the home country tells the chosen countries its risk level and may add a note. The traveller sees neither | READY TO TEST | SRS v3.35 FR-OPS-072 |
| BR-PRF-84 | Web and app: before applying, a citizen of a member country gives employment status (someone without work says so), address and phone. The home country gets them with every application; the consent names them | READY TO TEST | SRS v3.36 FR-OPS-077, ADR-097 |
| BR-PRF-85 | Web and app: the trip form has a day of departure and of arrival, no time, side by side where there is room; "Flight Number / Sailing Number"; no airline. Departure today is possible | READY TO TEST | SRS v3.36 FR-APP-130 |
| BR-PRF-86 | App: step 1 of "Show me how" shows two ways to enter the three details: scan the two lines, or type them | READY TO TEST | ADR-097 decision 10 |
| BR-PRF-87 | App: separate messages for no chip, another chip, details that do not open the chip, found but not opened, and contact lost | READY TO TEST | SRS v3.36 FR-APP-131 |
| BR-PRF-88 | App: after three refusals of the passport details the picture of the page is offered; before that a typing mistake does not open it | READY TO TEST | SRS v3.36 FR-APP-132 |
| BR-PRF-89 | App: an error of the face service or the connection shows a message with "Try again"; the app stays open | READY TO TEST | SRS v3.36 FR-APP-133 |
| BR-PRF-90 | Phone, web and app: the bottom bar has the word of the open page only; the others are icons. iOS keeps its own bar | READY TO TEST | SRS v3.37 FR-APP-134 |
| BR-PRF-91 | Web and app: address asks country, then city, then the lines. A member's city comes from its list or is typed after "My city is not in the list"; other countries: typed | READY TO TEST | SRS v3.37 FR-APP-135 |
| BR-PRF-92 | Web and app: My trips has Upcoming and Past; "New trip" opens its own page; also a button on each approved country | READY TO TEST | SRS v3.37 FR-APP-136 |
| BR-PRF-93 | Web and app: a bin with a question replaces "Remove" for trips, names, documents, passport and credentials | READY TO TEST | SRS v3.37 FR-APP-136 |
| BR-PRF-94 | A cancelled trip stays under Past as Cancelled and the destination is told | READY TO TEST | SRS v3.37 FR-APP-137 |
| BR-PRF-95 | Web and app: the card turns. Front: photo, flag, nationality, name as in the passport, number, end. Back: countries by name with their end. Below only Google Wallet (app) and the printed card | READY TO TEST | SRS v3.37 FR-APP-138 |
| BR-PRF-96 | End dates are the same day on every page and in every time zone | READY TO TEST | SRS v3.37 FR-APP-139 |
| BR-PRF-97 | Web and app: the application page ends with "Add a country" or "You have applied to all member countries", and says when renewal opens | READY TO TEST | SRS v3.37 FR-APP-140 |
| BR-PRF-98 | Web and app: one consent line with links to the terms page. New terms are asked again at the next application, added country or renewal | READY TO TEST | SRS v3.37 FR-APP-141 |
| BR-PRF-99 | Web and app: texts that only explain are gone; errors, reasons, amounts and "not refundable" stay | READY TO TEST | SRS v3.37 ADR-098 decision 13 |
| BR-PRF-08 | Non-member declaration ("last visited member" / "first visit") | REPLACED by the residence permit question (BR-START-06) on the web and in the app | ADR-061 |

### 5.3 Page sections and behaviour

| ID | Section | Behaviour | Status |
|---|---|---|---|
| FR-PRF-01 | Under review banner | Shown in DuplicateReview / ContinuityReview: cannot apply until resolved | BUILT |
| FR-PRF-02 | Personal details | Given names, surname, date of birth, nationality (3 letters) + non-member declaration. Member citizen of another member refused here (FR-START-07) | BUILT |
| FR-PRF-03 | Travel documents | Type, issuing state (3 letters), number, expiry. Test prefixes: FAKE (fails authenticity), NOCHIP, BADCHIP (chip fails), LOST (reported lost/stolen) | BUILT |
| FR-PRF-04 | Names in other scripts | Add/remove up to 10 name variants. Each: script (Arabic, Latin, Cyrillic, Greek, Hebrew, Devanagari, Thai, Chinese), kind (native = same name in another script; alias = another name used; previous = former name), given names + surname (written in that script, max 100 chars each), optional transliteration scheme. Self-declared, not verified; stored encrypted; audited. Sent to a destination only if its service asks for that script | BUILT |
| FR-PRF-04a | Names in other scripts | Destination watchlist screening uses only the main (passport) name today; alias and previous names are not screened | BUILT (gap: see BR-PRF-15) |
| FR-PRF-05 | Identity verification | Web: "face token" field simulating the provider (tokens with spoof / lowmatch / nomatch fail). Android app: reads the chip and runs a real provider SDK, with no simulated outcome; the home country compares the live face with the chip photo (DG2), which is not stored and never sent to a destination (ADR-075, SRS 6.29). Provider outage: nothing recorded, traveller retries. Evidence table shows each check, outcome, confidence, provider, date; evidence valid 365 days | BUILT (web is a simulation; Android real check needs the provider licence and a device test, O50) |
| FR-PRF-06 | Financial evidence | Two ways: connect a bank (open banking, simulated; source verified) or upload a PDF/JPEG/PNG up to 5 MB (file type checked by content, not only name). Provider (simulated) classifies it (bank statement, salary certificate, payslip, tax document, sponsorship letter) and extracts figures | BUILT |
| FR-PRF-06a | Financial checks | VNTI's own checks on the extracted data: unclassified document, opening+credits-debits != closing, broken running balance, duplicate transactions, missing pages, inverted/future period, transactions outside the period, statement older than 120 days (stale), mixed currencies, identical file already used by ANOTHER profile, provider authenticity indicators. Issues shown to the traveller and the destination | BUILT |
| FR-PRF-06b | Financial privacy | TODAY: the file stays encrypted in the home country's vault and is never sent (changes with BR-PRF-20). A destination receives only the figure groups its service asks for (period, balances, income, quality), only when the traveller applies | BUILT |
| FR-PRF-06c | Financial selection | Only the most recently analysed document is shared, whatever its type; deleting it makes the previous one current | BUILT (gap: see BR-PRF-16) |
| FR-PRF-07 | Employer | Required before applying when the home country approves first (SRS v3.36), else optional. Organisation (1-200 chars), role (1-100), organisation country (ICAO 3-letter code), registration number (optional, max 64). Stored encrypted. Sent only to destinations whose service asks for "employer", with consent at apply time | BUILT |
| FR-PRF-07a | Employer change | When changed or removed, every destination that already received it on an application in progress OR granted is told automatically (new consent record "authorisation maintenance"); the traveller sees which countries were informed. The officer sees "The traveller changed their employer", the application holds the new value, status does NOT change by itself; the officer records a review note and may revoke separately if their rules require | BUILT |
| FR-PRF-08 | Address and phone | Address, city, country, phone required when saved; removing sends nothing to anyone | BUILT |
| FR-PRF-09 | Saved documents | Uploads kept by type, reused when applying/adding a country/renewing; each country receives its own copy | BUILT |
| FR-PRF-10 | Home attestation | Optional request with consent to the country of nationality (when it is a member) | BUILT |

### 5.4 Test scenarios

| ID | Type | Given / When / Then | Status |
|---|---|---|---|
| TS-PRF-01 | E2E | New traveller adds details + passport + valid face token: status Active, evidence rows Passed | BUILT |
| TS-PRF-02 | E2E | Passport number starting FAKE: verification fails, status CorrectionRequired | BUILT |
| TS-PRF-03 | E2E | BADCHIP: chip check Failed, profile not Active | BUILT |
| TS-PRF-04 | E2E | Face token containing "spoof": liveness failed, not Active | BUILT |
| TS-PRF-05 | INT | Second account in the same country with same name, date of birth, nationality: DuplicateReview; resolved by a profile reviewer in the government portal | BUILT |
| TS-PRF-06 | INT | KYC simulator outage switched on: error "try again later", no evidence recorded | BUILT |
| TS-PRF-07 | E2E | Active profile adds a new passport and verifies: ContinuityReview | BUILT |
| TS-PRF-08 | INT | Financial file over 5 MB: refused | BUILT |
| TS-PRF-10 | INT | NOCHIP passport: profile can become Active; at the destination the chip finding is "review required" and the case goes to an officer | BUILT |
| TS-PRF-11 | E2E | Officer opens a case of a chip-verified traveller: chip status "Verified" and "Passive Authentication re-verified by this destination" shown | BUILT |
| TS-PRF-12 | INT | Destination without a current CSCA for the issuing state: chip check "review required", not failed | BUILT |
| TS-PRF-13 | INT | Simulated chip: server-run Active Authentication passes with a fresh challenge and fails on a replayed answer; server-run Chip Authentication passes for a genuine chip and fails for a chip without the private key (clone) | BUILT IN PR 41 (plan item 7); INT test AppChipReadTests, ChipAuthenticityTests |
| TS-PRF-14 | E2E | JM sets "chip passport required"; NOCHIP traveller tries to add JM: refused before payment with an explanation | BUILT IN PR 41 (plan item 8) |
| TS-PRF-15 | E2E (mobile) | Non-chip passport photo uploaded: fields filled from the MRZ; a photo with a wrong check digit is rejected; officer sees "MRZ read, no chip" | BUILT IN PR 41 (plan item 9); INT test AppChipReadTests (server side; the mobile screen is tested by hand) |
| TS-PRF-16 | INT | 11th name variant: refused. Latin letters in an Arabic-script entry: refused | BUILT |
| TS-PRF-17 | INT | Traveller declares alias "X" that is on the simulator watchlist; main name is clean: screening raises a possible match on the alias | BUILT IN PR 41 (plan item 11); INT test IdentityAndRetentionTests (native-script name) |
| TS-PRF-18 | INT | Upload a .txt renamed to .pdf: refused ("upload a PDF, JPEG or PNG") | BUILT |
| TS-PRF-19 | INT | Same statement file uploaded by two profiles: second shows "duplicate-document" | BUILT |
| TS-PRF-20 | INT | Statement ending 121 days ago: "stale" issue | BUILT |
| TS-PRF-21 | INT | Destination asks for balances only: package has balances, no income figures, no file | BUILT |
| TS-PRF-22 | E2E | JO blocks "tax document" for TT; traveller applies to TT, whose service requires it: warning before payment; TT officer sees "withheld by the hosting country" | BUILT IN PR 41 (plan item 12); INT test FinancialEvidenceTests (withheld bank statement) |
| TS-PRF-23 | INT | Destination asks for a bank statement: receives the bank statement file plus figures and issues, even if a payslip was uploaded later | BUILT IN PR 41 (plan item 12); INT test FinancialEvidenceTests |
| TS-PRF-24 | E2E | Granted JM traveller (JM asked for employer) changes employer: traveller sees "JM informed"; JM officer sees the change banner, completes review with a note; authorisation stays active | BUILT |
| TS-PRF-25 | INT | Employer country "JM" (2 letters): refused | BUILT |
| TS-PRF-26 | E2E | JO portal, passport number not on http://localhost:5300/registry/jor: the message says the country has no passport with this number. Add the person there with another birth date: the message says other names or another date of birth. Correct the entry: the check passes | READY TO TEST |
| TS-PRF-27 | E2E | Before the check: change the number, save, reopen, remove the passport, add it again. After the check: only "Change passport" is offered | READY TO TEST |
| TS-PRF-28 | E2E | During a slow save press Escape and click: nothing happens, typed values stay | READY TO TEST |
| TS-PRF-29 | App | First start: both buttons disabled; select a nationality; Create account; "Send me a code" on the empty form shows an error under each field | READY TO TEST |
| TS-PRF-30 | App | Stop the home service, send a form: error page, back, the values are still there. Open the app in flight mode while signed in: error page, then Try again with a connection | READY TO TEST |
| TS-PRF-31 | E2E, App | Passport "No chip" without a picture: error under the field. With it: identity check, "Under review". Officer (Citizen profiles, Passports checked by an officer) asks for a new picture with a note; the traveller sees the note on the passport step, sends a new one, the officer accepts, the application goes on | READY TO TEST; INT test PassportWithoutChipTests |
| TS-PRF-32 | App | Jordanian through Jamaica: all countries ticked, Jamaica fixed, no fee per country; pay in the app, it returns by itself; after the grant buy an entry right under My trips and get clearance | READY TO TEST |
| TS-PRF-33 | App | Switch to Arabic on the first screen and in Settings: every page changes and reads right to left | READY TO TEST |
| TS-PRF-34 | App | Select Jamaica: the top line is green, gold and black, buttons are green. Select Trinidad and Tobago: red, white and black line, black buttons. Sign in: the same colours on every page. Open the service page of another country: its colours, and yours again after going back | READY TO TEST |
| TS-PRF-35 | App | First screen, Potential countries: open the five sections, filter the countries by region, tier and proposition, open one country and one of its sources; compare with the page in the portal | READY TO TEST |
| TS-PRF-36 | App | Publish a warning in the operator portal; after the next sync it shows on the app's first screen. Remove it: it is gone at the next start | READY TO TEST |
| TS-PRF-37 | App | Granted application: number, validity and signed credential show, and the number equals the portal's. Card: country codes. Profile: both photos, large when tapped | READY TO TEST |
| TS-PRF-38 | App | Settings, Light or dark: every page changes at once and keeps the country's colours; after closing and opening the app the choice stays | READY TO TEST |
| TS-PRF-39 | App | Publish a new title, step and question in the operator portal; after the sync they show on the app's first screen, also after a restart without a connection | READY TO TEST |
| TS-PRF-40 | Web, app | Activate country settings with a title; the traveller portal's header and the app's pages show it after the country's next profile message; Arabic shows the Arabic title | READY TO TEST |
| TS-PRF-41 | Web, app | One country granted, one still deciding: no order button, the reason shows. All decided: order with an address; http://localhost:5300/print shows it; mark it delivered; order again: version 2 | READY TO TEST |
| TS-PRF-42 | App | Add to Google Wallet, Cancel: nothing opens. Agree: the simulator's page shows name, card number and countries, not the passport number | READY TO TEST |
| TS-PRF-43 | App | Press "Read the chip" without a passport: after 40 seconds "No chip was found". Press "Try again" and hold the passport: the four steps get their ticks | READY TO TEST |
| TS-PRF-44 | App | Switch NFC off, open the identity check: "Open the NFC settings" shows. Switch it on and return: the button is gone and the chip can be read | READY TO TEST |
| TS-PRF-45 | Web, app | Let an identity check fail, press Back and Next: the message is gone | READY TO TEST |
| TS-PRF-46 | Web, app | Pass the identity check: "Review and pay" shows without another press; "Submit and pay" opens the payment | READY TO TEST |
| TS-PRF-47 | App | Read the chip in step 1: name, date of birth and passport are filled in. Take the selfie: the chip is not asked for again | READY TO TEST |
| TS-PRF-48 | App | Let one read fail: "use a picture of the page" shows. Send it, take the selfie, "Under review". The officer's case says "Chip not read"; accept it and continue | READY TO TEST |
| TS-PRF-49 | Web, app | Submit without paying: status Draft, the officer's queue does not have it. Change the draft: countries and answers are filled in. Discard it: a new application can start | READY TO TEST; INT test DraftApplicationTests |
| TS-PRF-50 | Web, app | Submit without paying and keep the payment page open in another tab. Discard the application, then pay in that tab: the application is back, paid, and Jordan's officers see it | READY TO TEST; INT test DraftApplicationTests |
| TS-PRF-51 | App | Pay in the app: the payment page closes, a waiting screen shows until the payment is confirmed, the app stays open | READY TO TEST |
| TS-PRF-52 | Web, app | Discard the draft and start again: the details are filled in, chip and face are asked again; send without them is not possible | READY TO TEST |
| TS-PRF-53 | Web, app | Traveller who needs an entry right: add a trip, fail the selfie: no payment page, no entry right. Repeat and pass: payment page, pay, the trip goes to "Checking" and then gets its answer without another step | READY TO TEST |
| TS-PRF-54 | Web, app | Remove a trip that waits for payment and add it again with the same type: the same payment is offered, not a second one | READY TO TEST |
| TS-PRF-55 | App | Sign out at the end of My profile: Cancel stays, Sign out leaves; no other page has it. Open a date in light and in dark: both buttons are readable and work | READY TO TEST |
| TS-PRF-56 | App | Fail a chip read, discard the draft, start again: the chip is asked first and the page picture is not offered | READY TO TEST |
| TS-PRF-57 | Web, app | Open an application with two decided countries: both lines are closed; open the one with a fee due: it is open and shows the payment | READY TO TEST |
| TS-PRF-58 | INT | JM switches the refusal reason off and refuses: the traveller reads the note, not the reason; test RefusalReasonTests | BUILT |
| TS-PRF-59 | INT | The traveller answers a question twice: the second answer is refused with `already-answered`, the status is Resubmitted, the answer can be read back; test ActivityCatalogueTests | BUILT |
| TS-PRF-60 | INT | A trip without the confirmation of the passport is refused; test TripTests | BUILT |
| TS-PRF-61 | DEVICE | Card of a passport read by chip and of one without a chip: the chip photo, the live photo | READY TO TEST |
| TS-PRF-62 | DEVICE | Chip guide on a real phone: opens the first time, the circle is at the phone's antenna, the last position reads a chip in the photo page | READY TO TEST |
| TS-PRF-63 | INT, E2E, App | Apply without employment, then without address and phone: refused with the field named. With them: the home country has both, a destination that did not ask has neither; test HomeFirstTests | READY TO TEST |
| TS-PRF-64 | DEVICE | Type a wrong expiry date and read the chip: "These details do not open the chip" with the three values. Three times: the picture of the page is offered | READY TO TEST |
| TS-PRF-65 | DEVICE | Stop the face service, then do the face check: a message with "Try again", the app does not close | READY TO TEST |
| TS-PRF-66 | E2E, App | Trip that departs today: accepted. Yesterday: refused under the field | READY TO TEST |
| TS-PRF-67 | DEVICE | Bottom bar before and after the first application, English and Arabic, light and dark: one word, nothing cut off | READY TO TEST |
| TS-PRF-68 | E2E, App | Address in Jordan with a city of the list, then with "My city is not in the list"; address in a country that is no member: typed | READY TO TEST |
| TS-PRF-69 | E2E, App | Plan a trip on the New trip page, cancel it with the bin: it is under Past as Cancelled; the destination's officer sees Cancelled | READY TO TEST |
| TS-PRF-70 | DEVICE | Turn the card twice; compare the end date with the application page and the officer portal: the same day | READY TO TEST |
| TS-PRF-71 | E2E, App | Publish terms in the operator portal, wait 5 minutes, apply with a page opened before: refused with "The terms changed"; agree again: accepted | READY TO TEST |
| TS-PRF-09 | INT | Typed surname differs from the chip DG1 surname: verification refused | BUILT IN PR 41 (plan item 6); INT test DocumentDataMatchTests |

## 6. Destination decision notes (government portal case page; partial, more when the case page is walked through)

| ID | Rule / behaviour | Status |
|---|---|---|
| FR-DEC-01 | Today: officer types a free reason code (required) and, for a refusal, a reason text; only the code reaches the hosting country and the traveller; the text stays at the destination | BUILT |
| BR-DEC-01 | Reason chosen from a country-managed lookup (EN/AR) on approve and refuse; optional free text | BUILT IN PR 41 (plan item 13) |
| BR-DEC-02 | Traveller-visible note (lookup label + optional free text) sent through the hosting country and shown in the traveller's language; separate internal note never leaves the destination | BUILT IN PR 41 (plan item 13) |
| BR-DEC-03 | Per-country setting whether free text may be sent to the traveller; the form warns the officer that it will be sent | BUILT IN PR 41 (plan item 13) |
| BR-DEC-04 | The hosting country receives the outcome and lookup code only, never the destination's free text | BUILT IN PR 41 (plan item 13) |
| TS-DEC-01 | E2E: JM officer refuses with lookup "insufficient funds" + free text; traveller sees both in Arabic/English; JO (host) staff see outcome + code only; internal note visible only in JM | BUILT IN PR 41 (plan item 13); INT test PilotGovernanceTests |
| TS-DEC-02 | E2E: JM turns free text off; the decision form has no traveller free-text field | BUILT IN PR 41 (plan item 13) |

## 6A. Answering a destination's information request (web `/applications` and the Android app)

| ID | Rule / behaviour | Status |
|---|---|---|
| BR-RFI-01 | When a destination asks for information, the application shows "Action" with the question and the answer-by date | BUILT |
| BR-RFI-02 | If the request names documents, the traveller attaches one file per document in the answer (web: file field; app: choose a file or take a photo); PDF, JPEG or PNG, at most 5 MB each and 10 MB together; optional documents are marked "(optional)" | BUILT IN PR 43 (O37, O40) |
| BR-RFI-03 | If the request names a form, its fields appear in the answer in the traveller's language, required fields marked; lists show labels and send codes; dates as yyyy-mm-dd; yes/no as a switch | BUILT IN PR 43 (O37, O40) |
| BR-RFI-04 | The text answer is required only when neither documents nor a form are asked | BUILT IN PR 43 (O37) |
| BR-RFI-05 | The files go only to the destination that asked, for that application; they are not added to the traveller's reusable profile documents | BUILT IN PR 43 (O37) |
| BR-RFI-06 | The app describes Suspended ("not valid for travel until the destination lifts the suspension") separately from Revoked | BUILT IN PR 43 (O40) |
| TS-RFI-01 | INT: a Document step asks for "Bank reference letter"; a text-only answer returns 400, a non-PDF file returns 400, a PDF with text is accepted and the officer sees it under "Bank reference letter" | BUILT IN PR 43; INT test ActivityCatalogueTests |
| TS-RFI-02 | Device: on the Android app, open the application in "Action", take a photo for the requested document, fill the form, send; the officer sees the photo and the labelled answers | READY TO TEST (PR 43, app built in CI only) |

## 7. Test data (local stack)

- Travellers: `demo01@travellers.vnti.test` to `demo12@travellers.vnti.test` (off by default on the local stack; with `VNTI_DEMO_TRAVELLERS=true` the simulator creates them about four minutes after start; progress at `http://localhost:5300/seed`).
- Staff: `officer@jm.vnti.test`, `reviewer@jm.vnti.test`, `profiles-admin@jm.vnti.test` and the same pattern per country; all listed in the Test users panel. Passwords are generated per stack and never committed.
- Email codes: simulator mailbox at `http://localhost:5300`.
- Local URLs: `docs/development/local-stack.md`.

## Change log

| Version | Date | Change |
|---|---|---|
| 0.1 | 18 Dec 2026 | Sections 0 to 4: product summary, sign-in, choose nationality, test data |
| 0.2 | 18 Dec 2026 | BR-CORE-04 agreed; section 4 register and email confirmation; test data moved to 5 |
| 0.3 | 18 Dec 2026 | BR-REG-03 clarified, BR-REG-06/07 and TS-REG-10/11 (cross-country duplicates accepted, destination history check planned) |
| 0.4 | 18 Dec 2026 | Section 5 traveller profile; plan item 5 confirmed; test data moved to 6 |
| 0.5 | 18 Dec 2026 | BR-PRF-07 planned (item 6); chip server-side, no-chip and officer view rules; AA/CA and chip-required proposed |
| 0.6 | 18 Dec 2026 | Clone detection and chip-required setting planned (items 7, 8) |
| 0.7 | 18 Dec 2026 | Item 7 corrected: Chip Authentication also verified on the server (server as terminal, phone relays) |
| 0.8 | 18 Dec 2026 | Passport OCR rule BR-PRF-14 (plan item 9) |
| 0.9 | 18 Dec 2026 | BR-CORE-05 mobile-only target (plan item 10) |
| 0.10 | 18 Dec 2026 | Names in other scripts detailed; alias screening gap proposed (BR-PRF-15) |
| 0.11 | 18 Dec 2026 | Alias screening planned (item 11); financial proof detailed; BR-PRF-16 proposed |
| 0.12 | 18 Dec 2026 | Attachment sharing per destination and financial files sent by default (plan item 12) |
| 0.13 | 18 Dec 2026 | Section 6 decision notes (plan item 13); test data moved to 7 |
| 0.14 | 18 Dec 2026 | Employer detailed |
| 0.15 | 18 Dec 2026 | BR-CORE-06 pre-clearance vs trip clearance (plan item 14) |
| 0.16 | 18 Dec 2026 | Profile form rules BR-PRF-21 (item 15); BR-CORE-07 home country not a destination (item 16) |
| 0.17 | 18 Dec 2026 | Documents only in the profile (item 17); purpose of travel is a drop-down in the trip form |
| 0.18 | 18 Dec 2026 | Guided profile-and-application flow, countries at step 2 (item 18) |
| 0.19 | 19 Dec 2026 | Section 6A information request answers with documents and form, web and app (O37, O40) |
| 0.20 | 23 Dec 2026 | BR-PRF-24 to 27, password confirmation at registration (SRS v3.22) |
| 0.21 | 24 Dec 2026 | BR-PRF-28 to 32, TS-PRF-26 to 28 (SRS v3.23, ADR-077) |
| 0.22 | 24 Dec 2026 | BR-PRF-33 to 36, TS-PRF-29 and 30 (SRS v3.24, ADR-078) |
| 0.23 | 25 Dec 2026 | BR-CORE-08 and 09, BR-AUTH-08 and 09, BR-REG-08, BR-PRF-37 to 39, TS-REG-12, TS-PRF-31 to 33; FR-REG-02, TS-REG-01 and 02, BR-PRF-08 and 10 changed (SRS v3.25, ADR-079) |
| 0.24 | 25 Dec 2026 | BR-PRF-40 and 41, TS-PRF-34 and 35 (SRS v3.26, ADR-080) |
| 0.25 | 25 Dec 2026 | BR-PRF-42 to 44, TS-PRF-36 to 38 (SRS v3.27, ADR-080) |
| 0.26 | 25 Dec 2026 | BR-PRF-45 to 48, TS-PRF-39 to 42 (SRS v3.28, ADR-081, ADR-082) |
| 0.27 | 25 Dec 2026 | BR-PRF-49 to 51, TS-PRF-43 to 46 (SRS v3.29) |
| 0.28 | 29 Dec 2026 | BR-PRF-52 to 58, TS-PRF-47 to 49 (SRS v3.30, ADR-083); BR-PRF-49 now 40 seconds |
| 0.29 | 29 Dec 2026 | BR-PRF-57 amended, BR-PRF-59 to 61, TS-PRF-50 and 51 (SRS v3.31, ADR-084) |
| 0.30 | 29 Dec 2026 | BR-PRF-62 to 67, TS-PRF-52 to 55, BR-PRF-01 and BR-CORE-09 amended (SRS v3.32, ADR-086 to ADR-088) |
| 0.31 | 29 Dec 2026 | BR-PRF-68 to 73, TS-PRF-56 to 58, BR-PRF-67 and TS-PRF-55 amended (SRS v3.33, ADR-089) |
| 0.32 | 30 Dec 2026 | BR-PRF-74 to 83, BR-AUTH-10 to 12, BR-REG-09, TS-PRF-59 to 62, TS-AUTH-13 and 14; BR-AUTH-03 amended, BR-REG-05 withdrawn (SRS v3.35, ADR-092 to ADR-096) |
| 0.33 | 31 Dec 2026 | BR-PRF-84 to 89, TS-PRF-63 to 66; BR-PRF-05 and FR-PRF-07 amended (SRS v3.36, ADR-097) |
| 0.34 | 31 Dec 2026 | BR-PRF-90 to 99, TS-PRF-67 to 71 (SRS v3.37, ADR-098) |
