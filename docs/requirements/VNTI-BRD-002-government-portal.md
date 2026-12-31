# VNTI-BRD-002: Government (officer) portal, agreed behaviour

Companion to VNTI-BRD-001 (traveller side, kept by the traveller walkthrough). This file covers the government portal and is updated page by page in the officer portal walkthrough (thread "Explain officer portal pages"). Status values: BUILT (on trunk, or "BUILT in PR 42" until that pull request is merged), READY TO TEST (test scenario not yet run by a tester), PLANNED (agreed, in plans/officer-portal-planned-changes.md as "OP item N"), PROPOSED (awaiting the product owner).
Test data and local URLs: see VNTI-BRD-001 section 7.

## 1. Landing, menu and Applications queue

Plan references "OP item N" point to plans/officer-portal-planned-changes.md (separate from the traveller plan).

### 1.1 Business rules

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-GOV-01 | After sign-in: country administrator lands on Staff; anyone who can read cases lands on Applications; profile-only staff land on their own Citizen profiles page (not the dashboard) | BUILT | routes/+page.server.ts |
| BR-GOV-02 | The menu shows only pages the account's permissions allow; the API checks the same permissions again | BUILT | ADR-039 |
| BR-GOV-03 | Built-in roles: officer (cases only), supervisor (cases, workflow configuration, most configuration), country admin (configuration and access, no case content), profile reviewer/admin (Citizen profiles only), technical admin (everything). Roles editable; time-limited personal exceptions | BUILT | Permissions.cs, ADR-055 |
| BR-GOV-04 | Every search/list page has a From/To date range: From not after To, neither after today, both required once one is given; errors under the field; same checks on the server (HTTP 400); default last 30 days; maximum span 1 year; dates are the country's local day | BUILT in PR 42 (OP item 1) | |
| BR-APP-01 | The Applications queue lists every application sent to this country, 50 per page, in fixed queue order: earliest decision due, then traveller priority, then expedited, then oldest | BUILT | SvcCaseReview.cs |
| BR-APP-02 | Search by application number (exact), passport number (exact, via protected document lookup) and name (exact normalised full name or surname, via a protected name lookup; no partial or fuzzy search); filters nationality, risk, status, overdue only, expedited/priority, date range. Every search is audited (who searched what) | BUILT in PR 42 (OP item 2) | |
| BR-APP-03 | Quick views My cases / Unclaimed / All; "Claim next" assigns the top case in queue order to the officer; the button shows only while there is a case to take (SRS v3.29) | BUILT in PR 42 (OP item 3) | |
| BR-APP-04 | List columns: no Product column (shown on the case page); Risk column shows Low/Medium/High from likelihood x severity | BUILT in PR 42 (OP item 4) | |
| BR-APP-05 | Received, Decision due, Risk and Status sortable on the server (allow-listed columns); default order as BR-APP-01 | BUILT in PR 42 (OP item 5) | |
| BR-APP-06 | Opening a case that waits for an officer claims it for that person, if nobody holds it and they may decide it. Supervisors and administrators too (SRS v3.36). Leaving the page frees it at once when nothing was done. Every action needs the claim, for everyone. Not under the claim: reassign, release, requests to other countries, suspend, reinstate and revoke | READY TO TEST (SRS v3.35 FR-OPS-062, ADR-092) | SvcCaseReview.cs |
| BR-APP-07 | A claim ends after a per-country number of minutes without activity (default 30; typing and scrolling count, the page warns before), and when another case is opened and nothing was done on this one. A supervisor can reassign or release any claim, with a reason, audited | READY TO TEST (SRS v3.35 FR-OPS-062, ADR-092) | |
| BR-APP-08 | Two lists: "Our citizens" and "Foreign applicants", each with its own permissions to see and to decide. A case of the other kind is not found, by number or address either. A foreign applicant who waits for this country's first decision has the badge "First approver" | READY TO TEST (SRS v3.35 FR-OPS-071, ADR-095) | |
| BR-APP-09 | "Resubmitted" is shown and can be filtered from the traveller's answer until the country decides or asks again; the officer who asked is notified | READY TO TEST (SRS v3.35 FR-OPS-064, ADR-092) | |
| BR-APP-10 | "Waiting for supervisor approval", "Suspended" and "Revoked" can be filtered. The number field also finds an authorisation number | READY TO TEST (SRS v3.35 FR-OPS-069, ADR-094) | |
| BR-APP-11 | Both lists show and filter "New application" and "Renewal". Applications from before this version show nothing there | READY TO TEST (SRS v3.36 FR-OPS-076, ADR-097) | |
| BR-APP-12 | The menu shows a number at Our citizens, Foreign applicants and Trips: what waits and is free or yours; red when a case is late. Nothing when it is zero | READY TO TEST (SRS v3.37 FR-OPS-079, ADR-098) | |
| BR-GOV-07 | Country settings has six tabs and one save; a second administrator activates. Screening and trip workflow are chosen there, the application workflow is shown with a link. Menu: "Service setup" (was Pre-clearance), "Trips" (was Trip clearances) | READY TO TEST (SRS v3.35 FR-OPS-073, ADR-093) | |
| BR-GOV-05 | Staff are always shown by display name (email on hover), never by account id, in every list and record | BUILT in PR 42 (OP item 8) | |
| BR-GOV-06 | The portal wears its country's flag colours; Country settings > Branding can name others (activated by a second administrator, visible within a minute, also in the traveller portal). "Use the flag colours" goes back. Text stays readable in light and dark whatever is chosen | READY TO TEST | SRS v3.23 FR-OPS-054, ADR-077 |

### 1.2 Functional behaviour (built today)

- Columns: Number (opens the case), Applicant, Nationality, Product + version, Received, Status, Decision due (red "overdue" once passed), Claimed by (name, "Unclaimed" when a review task is open, empty when no officer task exists).
- Badges on the number: Expedited, Traveller priority, risk level (medium/high only today), Employer changed.
- Status filters: All, Under review, Under reconsideration, Information requested, Awaiting payment, In assessment, Granted, Refused, Withdrawn.
- TT auto-grants when every finding is satisfied, so clean TT cases can be Granted with no officer.

### 1.3 Test scenarios

| ID | Level | Scenario | Status |
|---|---|---|---|
| TS-GOV-01 | E2E | Country admin signs in, lands on Staff; officer signs in, lands on Applications | BUILT behaviour |
| TS-GOV-02 | E2E | Officer sees only Applications, Movements, Workflow runs in the menu; calling a configuration API with the officer token returns 403 | BUILT behaviour |
| TS-GOV-03 | INT | Date range: From after To, or To after today, or span over 1 year: page shows error under the field, API returns 400 | READY TO TEST (PR 42) |
| TS-APP-01 | INT | Search by exact passport number finds the case; partial number finds nothing; the search is written to the audit | READY TO TEST (PR 42) |
| TS-APP-02 | E2E | "Claim next" assigns the top unclaimed case in queue order; two officers pressing at once never get the same case | READY TO TEST (PR 42) |
| TS-APP-03 | INT | Deciding an unclaimed case returns 409 "claim first"; claim, then decide succeeds | READY TO TEST (PR 42) |
| TS-APP-04 | INT | Supervisor releases another officer's claim with a reason: task back to Unclaimed, audit entry written; claim idle longer than the country setting is released by the job | READY TO TEST (PR 42) |
| TS-APP-05 | E2E | As a supervisor open an unclaimed case: no return to step, terminate, hit resolution or trip clearance. Claim it: the actions show. A second person sees who holds it and no actions | READY TO TEST |

### 1.4 Known weaknesses (open, not yet decided)

- Separation of duties: a supervisor can both change workflow/services/fees/forms (products.manage) and decide cases. Recommended: remove configuration from the supervisor role.
- Officers cannot see the Dashboard (their own queue figures).

## 2. Case page (`/applications/<id>`)

### 2.1 Business rules

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-CASE-01 | When this country decides first (home or primary country), a warning banner under the page header says so and lists the destinations waiting for this decision; they receive the application only if it is approved | BUILT in PR 42 (OP item 9) | ADR-049 |
| BR-CASE-02 | The decision form appears only to the officer who claimed the case; grant or refuse needs a reason code; refuse also needs a written explanation | BUILT in PR 42 (OP item 6) | SvcCaseReview.cs |
| BR-CASE-03 | This country's own risk (likelihood x severity, matched rules) is the only one that counts here; the home country's level is shown beside it (BR-CASE-22) | READY TO TEST | ADR-055, ADR-095 |
| BR-CASE-04 | Actions are shown by permission, never by role name. There is no refund action (SRS v3.31, ADR-084) | BUILT in PR 42 (OP items 10,) | |
| BR-CASE-05 | The country's traveller screening workflow is selected in Country settings and runs automatically when the application is received | BUILT in PR 42 (OP item 11) | FR-SEC-001 |
| BR-CASE-06 | Findings show plain-language rule names (EN/AR), code on hover | BUILT in PR 42 (OP item 12) | |
| BR-CASE-07 | Requests to another member country are made from the Country requests page (application by number, member country drop-down, purpose, legal basis from a lookup, scope), not from the case page; the case page links to the requests about that traveller | BUILT in PR 42 (OP item 13) | |
| BR-CASE-08 | Withdrawn 30 Dec 2026: there is one case page, without a choice of single page or tabs (BR-CASE-16) | WITHDRAWN | ADR-090 |
| BR-CASE-09 | Only the person holding the claim can resolve a screening hit (API enforced); a supervisor claims too | READY TO TEST (ADR-085) | FR-SEC |
| BR-CASE-10 | An information request (manual or from a Document / Additional information step) may name documents and a form; the case page shows the documents asked, the form's name, the traveller's text, the form answers with their labels (list answers shown by option label), and the files among the attachments under the requested document's name | BUILT in PR 43 (O37) | FR-OPS-019 |
| BR-CASE-11 | "Take action" opens a dialog with the actions the officer may take, on home and destination cases. Claim, Take action, Release and Reassign are in one bar at the bottom, always in view; after an action the officer returns to the list, after a claim the officer stays | READY TO TEST | SRS v3.33 FR-OPS-051, v3.22 FR-OPS-053 |
| BR-CASE-12 | Documents asked for come from the lookup information-documents plus Additional document 1 to 5, with a note to the traveller | READY TO TEST | SRS v3.22 FR-OPS-052 |
| BR-CASE-13 | The case shows the passport photo and the identity check photo, Trip clearances the selfie of each trip | READY TO TEST | SRS v3.22 FR-APP-057, ADR-076 |
| BR-CASE-14 | Cases and travel records are always kept; there is no removal and no legal hold | READY TO TEST | SRS v3.33 FR-AUD-004, ADR-089 |
| BR-CASE-15 | Country settings have "Show the reason of a refusal" (on by default). The dialog tells the officer whether the traveller will read the reason; the reason of an approval is never given | READY TO TEST | SRS v3.33 FR-APP-119, FR-OPS-056 |
| BR-CASE-16 | The case page shows everything in one view, in twelve cards beside each other on a wide screen and below each other on a phone. A card or field without data is not shown. Steps and "needs your attention" are at the top; a point leads to its card | READY TO TEST | SRS v3.34 FR-OPS-057, FR-OPS-058 |
| BR-CASE-17 | Travel: one line per trip with booking, airline events, entry and exit from this country's own feeds, only where the country connects them. Days of stay are not calculated | READY TO TEST | SRS v3.34 FR-OPS-059 |
| BR-CASE-18 | The risk matrix is drawn as it was on the day of the assessment. Cases assessed before this version show the level without the matrix | READY TO TEST | SRS v3.34 FR-OPS-060 |
| BR-CASE-19 | After a change of employer the officer sees the earlier one (only for changes after this version). History includes every status of the authorisation | READY TO TEST | SRS v3.34 FR-OPS-061 |
| BR-CASE-20 | "Run the checks again" with a reason; the traveller is asked nothing and pays nothing, and the case always returns to the officer. It replaces "Return to a step"; "Stop the workflow" is gone | READY TO TEST | SRS v3.35 FR-OPS-063 |
| BR-CASE-21 | Grant opens with "All requirements are met" only when nothing speaks against it; else the officer picks, for example "Approved after officer review". Refuse opens without a reason | READY TO TEST | SRS v3.35 FR-OPS-065 |
| BR-CASE-22 | The home country's risk level and note stand in a card of their own at a destination. They do not change the destination's risk. "Not shared" and "Not assessed" are said | READY TO TEST | SRS v3.35 FR-OPS-072 |
| BR-CASE-23 | The approval is suspended, reinstated and revoked on the application page and the trip page | READY TO TEST | SRS v3.35 FR-OPS-069 |
| BR-CASE-24 | The page has a wide column of cards that are only as tall as their content, and a narrow one with risk, home country level, decisions and history. "Checks and rules" replaces Country rules, Identity checks, Security screening and Travel documents: every check once, with result, rule of this country and what was found; the detail opens per row. No overall score. Amends BR-CASE-16 | READY TO TEST | SRS v3.36 FR-OPS-075 |
| BR-CASE-25 | Points to review are marked in their rows, their group comes first, and the count in the bottom bar leads to the first. There is no band at the top | READY TO TEST | SRS v3.36 FR-OPS-075 |
| BR-CASE-26 | The page says New application or Renewal; a renewal names the approval before it with number and dates | READY TO TEST | SRS v3.36 FR-OPS-076 |
| BR-CASE-27 | An own citizen's page always has employment, phone and address, and a Travel card with the countries applied to: "Waiting for this decision", "Sent" or "Not sent". Trips to them are not shown | READY TO TEST | SRS v3.36 FR-OPS-077, FR-OPS-078 |
| BR-CASE-28 | The time to decide stands still while the traveller has to answer. In the last quarter the holder and the supervisors get a notice, when it is over the supervisors again. Nothing is decided by itself | READY TO TEST | SRS v3.37 FR-OPS-080, FR-OPS-081 |
| BR-CASE-29 | History shows the last steps in plain words; "Show more" opens all. It never runs under the bottom bar | READY TO TEST | SRS v3.37 FR-OPS-082 |
| BR-CASE-30 | Files show a small picture of the first page or the photo; a press opens the viewer with name and fingerprint | READY TO TEST | SRS v3.37 FR-OPS-083 |
| BR-CASE-31 | Take action on a home approval offers "Request information" | READY TO TEST | SRS v3.37 FR-OPS-084 |
| BR-CASE-32 | Country rules no longer ask for a review of every traveller because of a missing picture quality | READY TO TEST | SRS v3.37 ADR-098 decision 7 |
| BR-PKD-01 | One person with the permission puts a CSCA certificate in use, after comparing country, fingerprint, validity and source. The other holders are told. What a scheduled pull finds waits for one person. What a person pulls or uploads as a PKD file is in use at once | READY TO TEST | SRS v3.36 FR-ID-022, ADR-097 |
### 2.2 Sections built today (top to bottom)

Header (number, service, received, badges), Submission + Risk, Applicant, Trips, Evidence (evidence list, attachments with SHA-256, financial figures, external checks, screening hits with Resolve), Findings per dimension, Workflow control (supervisors), Decision + Request information, Decision result (authorisation, border sync), Requests and payment, History, Ask another country.

## 3. Trips (before 30 December 2026: Trip clearances; replaces Movements)

### 3.1 Business rules

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-TRIP-01 | A trip clearance request goes only to the destination it is for; the answer returns to the traveller's profile in the hosting country | BUILT | SvcTrips.cs, ADR-041, ADR-063 |
| BR-TRIP-02 | A destination sees only trip clearances made to itself, never those to other countries (example: a Jordanian profile asks TT and JM; TT cannot see the JM request and vice versa) | BUILT in PR 42 (OP item 16) | Agreed 19 Dec 08:37Z |
| BR-TRIP-03 | The hosting country (profile owner) sees all its profile holders' clearance requests to every destination, with status only, never the destination's reasons; access needs its own permission, every view is audited, and the traveller is told in the consent text | BUILT in PR 42 (OP item 16) | |
| BR-TRIP-04 | Overstay, extensions and fines are the immigration system's business. A country may let VNTI ask its own system whether the person has unpaid fines there; VNTI shows the answer, collects nothing and never sees another country's fines. Unpaid fines send the trip to an officer; "Not checked" does not | READY TO TEST | SRS v3.35 FR-OPS-068, ADR-093 |
| BR-TRIP-05 | Entry events from the immigration integration are still received: the first recorded entry clears "partially verified" | BUILT, kept | ADR-061 |
| BR-TRIP-06 | A trip with a finding waits for an officer, who clears it or confirms the finding with a reason, with the claim. A trip without a valid approval is answered at once | READY TO TEST | SRS v3.35 FR-OPS-066 |
| BR-TRIP-07 | A trip has its own page: photos, passport, travel, points for the officer, approval, entry right, earlier trips and crossings, fines. "Open the full case" needs the permission for the case | READY TO TEST | SRS v3.35 FR-OPS-067 |
| BR-TRIP-08 | The Trips list searches by arrival day, opens with today to one month ahead, at most one year; trips that need an officer come first whatever the days say | READY TO TEST | SRS v3.35 FR-OPS-067 |
| BR-TRIP-09 | A trip nobody decided before its arrival day leaves the queue and can no longer be decided | READY TO TEST | SRS v3.35 FR-OPS-066 |
| BR-TRIP-10 | A trip the traveller cancelled shows Cancelled and leaves the waiting trips and the number in the menu | READY TO TEST | SRS v3.37 FR-APP-137 |

### 3.2 Test scenarios

| ID | Level | Scenario | Status |
|---|---|---|---|
| TS-TRIP-01 | E2E | Jordanian traveller requests clearance for TT and JM: TT portal lists only the TT trip, JM only the JM trip, Jordan's "Our travellers" lists both with status | READY TO TEST (PR 42) |
| TS-TRIP-02 | INT | A staff member without the trips permission gets 403 on "Our travellers"; each allowed view writes an audit entry | READY TO TEST (PR 42) |
| TS-TRIP-03 | INT | A stay longer than allowed waits for an officer, its page claims it, confirming needs a reason, the traveller sees "action needed" without the text; test TripTests | BUILT |

## 4. Country requests (`/cross-border`)

### 4.1 Business rules

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-XB-01 | A destination may ask another member about an applicant (scopes: application history, decision history, authorisation status); the provider's supervisor releases selected scopes or refuses, with a note; the answer is signed by the provider's node; both sides audit | BUILT | SvcCrossBorder.cs, FR-FED-003..007 |
| BR-XB-02 | One page "Country requests" with Incoming and Outgoing tabs; requests are created there, not on the case page | BUILT in PR 42 (OP items 13, 17) | Agreed 19 Dec 08:41Z |
| BR-XB-03 | Each country sets a response target (days); overdue requests are flagged on both sides | BUILT in PR 42 (OP item 18) | Agreed 19 Dec 08:41Z |
| BR-XB-04 | Requests and answers go directly between requester and provider nodes, never through the traveller's hosting country; the provider matches by passport number + issuing country + date of birth (and earlier passport numbers the requester holds); no match answers "no record" | BUILT in PR 42 (OP item 19) | Today routed via hosting country |
| BR-XB-05 | The request may carry free text "Extra information requested" and the answer free text "Extra information shared"; both optional, audited and part of the signed answer | BUILT in PR 42 (OP item 19) | |
| BR-XB-06 | The provider may ask the requester a clarification question (3 to 2,000 characters) on an incoming pending request; the request shows "Clarification requested" on both sides until the requester answers; the answer returns it to Pending with a new response target counted from the answer; every question and answer is listed on the request, audited on both nodes | BUILT in PR 43 (O38) | FR-OPS-020 |
| BR-XB-07 | The requester may withdraw an outgoing request with a reason while it is Pending or Clarification requested; the provider sees "Withdrawn" and can no longer answer; an answered request cannot be withdrawn (HTTP 409) | BUILT in PR 43 (O38) | FR-OPS-021 |

### 4.2 Test scenarios

| ID | Level | Scenario | Status |
|---|---|---|---|
| TS-XB-01 | INT | JM asks TT a clarification question; TT sees "Clarification requested", answers; JM sees the answer and the request back in Pending, then releases | READY TO TEST (PR 43) |
| TS-XB-02 | INT | TT withdraws a pending request; JM sees "Withdrawn" and its decision returns 409; withdrawing an already answered request returns 409 | READY TO TEST (PR 43) |

### 4.3 Accepted consequences
- The provider receives the passport number from the requester and can infer the person applied there.
- A changed passport matches only if the requester sends the earlier number.

## 5. Approvals after the decision (the page `/authorisations` was removed on 30 December 2026 and leads to Applications)

### 5.1 Business rules

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-AUTHZ-01 | Withdrawn 30 Dec 2026: no list of its own; approvals are found in Applications (BR-APP-10) | WITHDRAWN | ADR-094 |
| BR-AUTHZ-02 | Active -> Suspend or Revoke; Suspended -> Reinstate or Revoke; Revoked and Expired are final; every change needs a reason and is audited; the wallet offer is withdrawn or reissued and the hosting country is notified | BUILT | |
| BR-AUTHZ-03 | A national ETA/eVisa revocation or suspension is followed automatically (reason national-system) | BUILT | ADR-033 |
| BR-AUTHZ-04 | The traveller sees Suspended and Revoked as different statuses | BUILT in PR 42 (OP item 20) | |
| BR-AUTHZ-05 | Who may suspend, reinstate and revoke is a country setting, for officers and supervisors: not allowed, needs a supervisor, at once. Default: officer suspends at once, may not reinstate, asks for a revocation; supervisor all at once. While a request waits the approval does not change. Nobody agrees to their own request, except a supervisor who may take that action alone (amended 30 Dec 2026) | READY TO TEST | SRS v3.35 FR-OPS-069, ADR-094 |
| BR-AUTHZ-06 | Reason from a country-managed lookup (EN/AR) + optional free text | BUILT in PR 42 (OP item 22) | |
| BR-AUTHZ-07 | Optional suspension end date with automatic reinstatement | BUILT in PR 42 (OP item 23) | |
| BR-AUTHZ-08 | Withdrawn 30 Dec 2026 with the page | WITHDRAWN | ADR-094 |

### 5.2 Test scenarios

| ID | Level | Scenario | Status |
|---|---|---|---|
| TS-AUTHZ-01 | INT | An officer asks for a revocation: the status is unchanged until a supervisor approves; a supervisor revokes alone; test AuthorisationControlTests | BUILT |
| TS-AUTHZ-02 | INT | Suspend with end date: after the date the job reinstates, issues a new wallet offer and notifies the traveller; traveller saw "Suspended", not "Revoked" | READY TO TEST (PR 42) |

## 6. Home attestations (removed)

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-HA-01 | There is no separate home-country "good standing" attestation; the home/primary country's first approval of the application is the evidence destinations receive ("approved by X on date Y"), and each destination's service says whether it requires it, uses it if present or ignores it | BUILT in PR 42 (OP item 25) | ADR-028, ADR-049 |
| BR-HA-02 | The old attestation tables, the stay-compliance discrepancies and the stay extension column are dropped with their rows (demo data only) | BUILT in PR 43 (O39) | FR-OPS-022 |

## 6A. Passports checked by an officer (`/profiles/passports`, Citizen profiles)

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-NCP-01 | The page lists the travellers of this country's profiles whose passport has no chip and who passed the live face check. Staff with the profile review permission see it | READY TO TEST | SRS v3.25 FR-APP-074 |
| BR-NCP-02 | The officer sees the picture of the page, the live photo, the typed details, each automatic check and "No chip read". Opening the picture is audited | READY TO TEST | FR-APP-075 |
| BR-NCP-03 | Three decisions: accept, ask for a new picture, refuse this passport. The last two need a note, which the traveller reads on the passport step and by e-mail | READY TO TEST | FR-APP-074 |
| BR-NCP-04 | A picture that is not accepted is deleted; a refused passport cannot be used again without a new entry | READY TO TEST | FR-APP-075 |
| BR-NCP-05 | A profile that also waits for duplicate review is decided there first | READY TO TEST | ADR-079 |
| BR-NCP-06 | The case says "No chip" or "Chip not read". For the second, a note says that a chip can be damaged on purpose. The destination's case shows the same difference | READY TO TEST | SRS v3.30 FR-APP-098, ADR-083 |
| BR-NCP-07 | An unpaid application is not in the queue. It is found by its number or with the status "Draft, awaiting payment" | READY TO TEST | SRS v3.30 FR-APP-102 |
| TS-NCP-01 | Ask for a new picture without a note: refused under the field. With a note: the case leaves the list; it comes back after the new picture | READY TO TEST; INT test PassportWithoutChipTests | |

## 7. Workflow, layer 1: facts

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-WF-01 | Workflow conditions read only named facts from this country's own case (applicant, application, answers, activity results, worst finding per dimension, all-satisfied, risk, own history, trip, HTTP results); never another country's data | BUILT | WorkflowConditions.cs, ADR-038 |
| BR-WF-02 | Conditions are nested AND/OR groups; operators equals, not equals, in, not in, greater/less (or equal), empty, not empty, contains; operators offered by fact type; facts shown by EN/AR name | BUILT | ConditionBuilder.svelte |
| BR-WF-03 | Outbound connections for HTTP steps are managed in the portal with dual control; secrets only in the secret store | BUILT in PR 42 (OP item 26) | |
| BR-WF-04 | Age, passport expiry and months of validity left are facts | BUILT in PR 42 (OP item 27) | |
| BR-WF-05 | Step types (built): activity/external check, policy, branch (labelled cases + else), parallel, timer, wait for event (timeout path), HTTP, notification, human task (role, due hours, allowed outcomes), auto-grant (only if every finding Satisfied, otherwise to a human), block (copied in at submit), end | BUILT | SvcWorkflowRuntime.cs |
| BR-WF-06 | No step refuses automatically; only a person refuses | BUILT, confirmed 19 Dec 09:09Z | SRS v1.2 |
| BR-WF-07 | Activities are catalogue entries managed in the portal (Operational = built-in behaviour keyed by code; HTTP via named connection; Notification; Document; Additional information via Forms); versioned with second-approver publish | BUILT in PR 42 (OP item 28) | AMAN FlowActivity model |
| BR-WF-08 | Activity blocks referenced by code + version and snapshotted at submit; inline one-off blocks allowed | BUILT in PR 42 (OP item 29) | |
| BR-WF-09 | Admins create new workflows and services from the portal (blank canvas; guided service form); workflows export/import with dependencies | BUILT in PR 42 (OP items 30, 31) | ADR-053 |
| BR-WF-10 | Auto-grant has an explicit fallback step | BUILT in PR 42 (OP item 32) | |
| BR-WF-11 | Several named risk matrices per country on Workflow > Risk matrices (code, EN/AR name, builder, live test); versioned; the submitter cannot publish, a second supervisor does; a published version never changes | BUILT in PR 44 | ADR-069, FR-OPS-023 |
| BR-WF-12 | A risk assessment step has a "Risk matrix" drop-down (country default or a published matrix); the version is pinned when the service is submitted; a branch before the step chooses the matrix by nationality or any fact | BUILT in PR 44 | FR-OPS-024, FR-OPS-025 |
| BR-WF-13 | The case page shows which matrix produced the risk level ("CARICOM v1", or DEFAULT); the country default (Country settings) still runs at intake | BUILT in PR 44 | FR-OPS-026 |
| BR-WF-14 | Demo seed: every country has STANDARD (member nationals) and NON-MEMBER (visited, first visit, resident) matrices, and the regional one of its real community (CARICOM, EAC, ECOWAS or SADC; none for Jordan); the destination service branches to them after the policy check (non-member nationals first, then the regional community, else STANDARD), and the home approval uses NON-MEMBER for non-member nationals; scores are synthetic | BUILT in PR 44 | |
| BR-WF-15 | Seeded workflows place reusable blocks (Workflow > Blocks: passport-checks, risk-by-nationality, trip-recheck) instead of repeating the same steps; officer review, auto-grant and the decision branch stay in the workflow | BUILT in PR 45 | ADR-070, FR-OPS-027 |
| BR-WF-16 | Country activities have no icon or colour | BUILT in PR 45 | FR-OPS-028 |
| BR-WF-17 | A draft version of a workflow, block, activity or risk matrix has "Delete draft" (with a confirmation); submitted and published versions cannot be deleted | BUILT in PR 45 | FR-OPS-029 |
| BR-WF-18 | On Workflow > Risk matrices the whole card opens the matrix | BUILT in PR 45 | FR-OPS-030 |
| BR-WF-19 | No Products page: "New service" is on Workflows, Simulate is in the workflow editor's Test tab, the legal-basis register is on Country settings (red banner on Workflows while it blocks publication); /products opens Workflows | BUILT in PR 46 | FR-OPS-031 |
| BR-WF-20 | An HTTP step may send personal data (names, date of birth, passport details, answers) only to a connection marked "may receive personal data", approved by a second administrator; only in a POST or PUT body; the run log names the fields, never the values | BUILT in PR 47 | FR-OPS-034 |
| BR-WF-21 | A notification goes to the traveller, officers or both; officers see a bell with the unread count and a My notifications page; the claiming officer is told, else every officer with the step's role | BUILT in PR 47 | FR-OPS-035 |
| BR-WF-22 | No Document activity: the officer asks for named documents (required or optional) and a form from the claimed case's Request information | BUILT in PR 47 | FR-OPS-036 |
| BR-WF-23 | Additional information picks a form of Workflow > Forms (required); its question is the introduction | BUILT in PR 47 | FR-OPS-037 |
| BR-WF-24 | "Applies to" is enforced when a service is submitted; "Auto process" is gone; each information step has its own result for conditions | BUILT in PR 47 | FR-OPS-038, FR-OPS-039 |
| BR-WF-25 | An HTTP activity sets what it sends (Send: field name + fact, up to 20) and what it reads back (Read back: name + JSON pointer, up to 10); GET sends nothing; personal data to a connection not approved for it is refused at submission; Submit and Publish are labelled buttons and each version says the next step | BUILT in PR 50 | FR-OPS-040, FR-OPS-041 |
| BR-WF-26 | Workflow > Lookups (as the reference platform's System > Lookups): lookups and their items, retire instead of delete, export and import; forms, choice questions and officer information forms take their options from it; a service version copies the active items in when submitted | BUILT in PR 51 | FR-OPS-042 to FR-OPS-046 |
| BR-WF-27 | No Service fees page: each country has one service, so the fee breakdown (lines, tax, exemptions, account codes, platform line, standard and expedited totals) is on the service version's Fees tab | BUILT in PR 52 | FR-DST-008 |
| BR-WF-28 | Workflow > Pre-clearance replaces Services: it opens the country's one service with its versions and workflow; "Set up pre-clearance" appears only when the country has none; Workflows has no New service button | BUILT in PR 53 | FR-OPS-047 |

### 7.1 Test scenarios (risk matrices)

| ID | Level | Scenario | Status |
|---|---|---|---|
| TS-RM-01 | INT | supervisor@tt creates STUDENTS, submits; publishing as the same user gives 403; supervisor2@tt publishes it | READY TO TEST (PR 44) |
| TS-RM-02 | INT | A service whose risk step names MISSING fails validation with "risk matrix 'MISSING' ... is not published" | READY TO TEST (PR 44) |
| TS-RM-03 | E2E | Jamaican traveller applies to TT: TT's case shows risk matrix CARICOM v1; a Syrian (non-member) traveller's case shows NON-MEMBER v1; a Barbadian traveller to Jordan shows STANDARD v1 | READY TO TEST (PR 44) |
| TS-WF-01 | E2E | Workflow > Blocks lists passport-checks, risk-by-nationality and trip-recheck (v1 published); opening the TT pre-clearance shows block steps "Passport and watchlist checks", "Risk by nationality" and "Re-check before a trip" | READY TO TEST (PR 45) |
| TS-WF-02 | INT | Create a new version of a workflow, delete the draft: it disappears; deleting a published version is refused | READY TO TEST (PR 45) |
| TS-WF-03 | E2E | Workflow > Activities: the add form has no icon or colour field | READY TO TEST (PR 45) |
| TS-WF-04 | E2E | Connections: propose a connection with "may receive personal data"; a second administrator applies it; an HTTP step can then send the surname; to the deployment's national-register the same service is refused | READY TO TEST (PR 47) |
| TS-WF-05 | E2E | Add a Notification step to officers (role officer) before review; submit an application; the officer's bell shows 1; opening the message goes to the case and clears it | READY TO TEST (PR 47) |
| TS-WF-06 | E2E | Claim a case, Request information with "Bank reference letter" (required) and a form; in the app, the traveller cannot send without the file; the officer sees the file and the form answers | READY TO TEST (PR 47) |
| TS-WF-07 | E2E | Workflow > Activities: the category list has HTTP, Notification and Additional information; Additional information needs a form; there is no Auto process | READY TO TEST (PR 47) |
| TS-WF-08 | E2E | Workflow > Activities: New activity, HTTP, add Send rows and a Read back row, save; Submit as supervisor@ with a note; the row says another account publishes; sign in as supervisor2@ and Publish; sending Surname to a connection not approved for personal data is refused at Submit | READY TO TEST (PR 50) |
| TS-WF-09 | E2E | Workflow > Lookups: purpose is listed with its items; add an item, retire another (still listed as Retired), export it, import a file with a new lookup; in Forms, a list field offers the library lookups; submit and publish a new service version and see the new item offered in the trip purpose list | READY TO TEST (PR 51) |
| TS-WF-10 | E2E | The Workflow menu has no Service fees; Workflow > Services > open the pre-clearance version > Fees: the right-hand breakdown shows each line with tax and account code, the platform line, the standard total and the expedited total (Not offered when there is no expedite line) | READY TO TEST (PR 52) |
| TS-WF-11 | E2E | Workflow menu shows Pre-clearance, not Services; the page shows the pre-clearance service, its fee, documents, entries, validity and versions; Change (new version) opens a draft and the page then offers Open draft; an old /services link lands on Pre-clearance; Workflows has no New service button | READY TO TEST (PR 53) |

## 8. Payments and the operator (ADR-073)

### 8.1 Business rules

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-PAY-01 | Each destination charges its own fee before it reviews: the case waits in Awaiting payment and the workflow starts only after that country is paid. A country that refuses after review keeps its fee | BUILT in PR 54 | FR-PAY-015 |
| BR-PAY-02 | Country settings offer per-country payment only; "one payment for every country" is withdrawn | BUILT in PR 54 | FR-PAY-016 |
| BR-PAY-03 | A country's fees are collected either by its own merchant (default) or by the operator, chosen per country by a setting (demo key `VNTI_PAYMENT_COLLECTION`) | BUILT in PR 54 | FR-PAY-017 |
| BR-PAY-04 | In operator mode the country's Settlement page still lists its orders as collected; the operator's statement for the country lists the same orders with the amount owed and a digest both sides can quote | BUILT in PR 54 | FR-PAY-019 |
| BR-PAY-05 | The shared traveller home page (hero, steps, questions, notices, potential countries) is edited in the operator portal, not here; each country's own pre-clearance content stays in this portal | BUILT in PR 54 | FR-OPS-049 |
| BR-PAY-06 | Fees are not refundable: no refund action, permission or column. The Settlement page names a payment for an application that stayed closed ("Paid for an application that stayed closed") | READY TO TEST | FR-PAY-025, FR-PAY-027 |

### 8.2 Test scenarios

| ID | Type | Scenario | Status |
|---|---|---|---|
| TS-PAY-01 | E2E | Country settings show "per-country payment" as the only mode; a JM citizen applying to JM and TT is approved by JM first, then TT shows Awaiting payment until paid, then starts its review | READY TO TEST (PR 54) |
| TS-PAY-02 | E2E | With `VNTI_PAYMENT_COLLECTION=operator`, the TT checkout shows merchant "VNTI operator"; after paying, the operator portal (http://localhost:3020) lists the payment as paid with TT's fee lines, and the TT case moves to review | READY TO TEST (PR 54) |
| TS-PAY-03 | E2E | In the operator portal, finance prepares a TT statement, a wrong transfer amount is refused, the right amount settles it | READY TO TEST (PR 54) |
| TS-PAY-04 | E2E | In the operator portal, content publishes a new hero title and a warning notice; within 5 minutes the traveller home page shows them; a content user cannot open Payments | READY TO TEST (PR 54) |
| TS-PAY-08 | E2E | In the operator portal, content publishes Terms in English and Arabic; the terms page of the traveller portal shows them with their version; publishing another change keeps that version | READY TO TEST |

### 8.1 One fee at home and entry rights (ADR-074)

| ID | Rule | Status | Source |
|---|---|---|---|
| BR-PAY-06 | The home approval service carries the one application fee; destination pre-clearance services take no payment (TT's former test fee is a trip-time entry right since SRS v3.18) | BUILT | FR-PAY-020, FR-APP-037 |
| BR-PAY-09 | A pre-clearance service cannot charge at application: its Entry fees tab shows only the entry types sold at trip time, and a version with fee lines or payment switched on is refused at publication | BUILT | FR-APP-042 |
| BR-PAY-07 | The pre-clearance service version's Fees tab has "Entry rights at trip time": entry types with code, name in every content language, nationalities, fee, entries (empty = unlimited), stay days and valid days (empty = until the pre-clearance ends) | BUILT | FR-PAY-021 |
| BR-PAY-08 | A paid entry right is issued through the country's eVisa system (simulated); each border entry uses one entry; the trip path can read trip.entryRight.type, trip.entryRight.entriesLeft and trip.entryRight.evisaReference | BUILT | FR-PAY-023, FR-PAY-024 |

| ID | Type | Test | Status |
|---|---|---|---|
| TS-PAY-05 | E2E | On the JM pre-clearance draft, Fees tab: add an entry type for JOR, submit and publish with a second account; a JOR traveller granted by JM sees it on Get clearance | READY TO TEST |
| TS-PAY-06 | E2E | A JOR traveller pays tourist-30 at the simulator; the right shows Issued with a JM-EV number; after one border entry from the simulator console it shows Used up | READY TO TEST |
| TS-PAY-07 | UI | Workflow, Pre-clearance, open the service: the tab is Entry fees with the currency and entry types, and there is no fee line, payment switch or expedited option; New service creates a free service | READY TO TEST |

## Change log

| Version | Date | Change |
|---|---|---|
| 0.1 | 18 Dec 2026 | Section 1: landing, menu, roles, Applications queue; date range rule and queue search/views/columns/sorting (OP items 1-5) |
| 0.2 | 18 Dec 2026 | Claims: required before decision, supervisor reassign, auto-release; staff shown by name (OP items 6-8) |
| 0.3 | 18 Dec 2026 | Section 2 case page; primary-country banner (OP item 9) |
| 0.4 | 18-19 Dec 2026 | Case page rules: permission-based actions, screening workflow from settings, rule names, no ask-another-country, two views (OP items 10-14) |
| 0.5 | 19 Dec 2026 | BR-CASE-07: ask another country kept, moved to Country requests page with drop-downs |
| 0.6 | 19 Dec 2026 | BR-CASE-09 hit resolution needs the claim (OP item 15) |
| 0.7 | 19 Dec 2026 | Section 3 trip clearances replace Movements (OP item 16) |
| 0.8 | 19 Dec 2026 | Section 4 country requests (OP items 17, 18; direct routing decided) |
| 0.9 | 19 Dec 2026 | BR-XB-04/05 direct requests matched by passport, free-text extra information (OP item 19) |
| 0.10 | 19 Dec 2026 | Section 5 authorisations (OP items 20-24) |
| 0.11 | 19 Dec 2026 | Section 6 home attestations removed (OP item 25) |
| 0.12 | 19 Dec 2026 | Section 7 workflow facts (OP items 26, 27) |
| 0.13 | 19 Dec 2026 | Workflow step types, no auto-refuse, AMAN-style activities/blocks/new workflow/new service (OP items 28-32) |
| 0.14 | 19 Dec 2026 | OP items 1-32 built in PR 42 (ADR-064 to ADR-068); statuses updated; test scenarios ready to test |
| 0.15 | 19 Dec 2026 | O37-O39 built in PR 43: BR-CASE-10 information request documents and form, BR-XB-06/07 clarification and withdrawal with TS-XB-01/02, BR-HA-02 old tables dropped |
| 0.16 | 19 Dec 2026 | BR-WF-11 to 14 several risk matrices per country, chosen in the workflow (ADR-069), TS-RM-01 to 03 |
| 0.17 | 21 Dec 2026 | BR-WF-15 to 19 seeded blocks, activities without icon or colour, draft deletion, clickable risk matrix cards, Products page folded in (ADR-070), TS-WF-01 to 03 |
| 0.18 | 21 Dec 2026 | BR-WF-20 to 24 activity changes (ADR-071): personal data to approved connections, officer notifications, officer document requests, forms for additional information, Applies to enforced; TS-WF-04 to 07 |
| 0.19 | 21 Dec 2026 | BR-WF-25 HTTP activity Send and Read back, labelled Submit/Publish; TS-WF-08 |
| 0.20 | 21 Dec 2026 | BR-WF-26 lookup library; TS-WF-09 |
| 0.21 | 21 Dec 2026 | BR-WF-27 Service fees page removed, breakdown on the Fees tab; TS-WF-10 |
| 0.22 | 22 Dec 2026 | BR-WF-28 Pre-clearance page replaces Services; TS-WF-11 |
| 0.23 | 22 Dec 2026 | Section 8 payments and the operator: BR-PAY-01 to BR-PAY-05, TS-PAY-01 to TS-PAY-04 (ADR-073) |
| 0.24 | 22 Dec 2026 | Section 8.1 one fee at home and entry rights: BR-PAY-06 to BR-PAY-08, TS-PAY-05, TS-PAY-06 (ADR-074) |
| 0.25 | 22 Dec 2026 | BR-PAY-09, TS-PAY-07: no application fee on a pre-clearance service (SRS v3.19, FR-APP-042) |
| 0.26 | 23 Dec 2026 | BR-CASE-11 to 13 (SRS v3.22, ADR-076) |
| 0.27 | 24 Dec 2026 | BR-GOV-06 country colours (SRS v3.23, ADR-077) |
| 0.28 | 25 Dec 2026 | Section 6A passports without a chip (SRS v3.25, ADR-079) |
| 0.29 | 25 Dec 2026 | BR-APP-03: "Claim next" only while there is a case (SRS v3.29) |
| 0.30 | 29 Dec 2026 | BR-NCP-06 and 07; section 6A renamed (SRS v3.30, ADR-083) |
| 0.31 | 29 Dec 2026 | BR-CASE-04 amended, BR-PAY-06 (SRS v3.31, ADR-084) |
| 0.32 | 29 Dec 2026 | BR-APP-06 and BR-CASE-09 amended: every action needs the claim, for everyone; "Our travellers" has the state "Waiting for the entry right" (SRS v3.32, ADR-085, ADR-087) |
| 0.33 | 29 Dec 2026 | BR-CASE-14 and 15; BR-APP-06, BR-CASE-04 and BR-CASE-11 amended (SRS v3.33, ADR-089) |
| 0.34 | 30 Dec 2026 | BR-CASE-16 to 19; BR-CASE-08 withdrawn (SRS v3.34, ADR-090) |
| 0.35 | 30 Dec 2026 | BR-APP-08 to 10, BR-GOV-07, BR-CASE-20 to 23, BR-TRIP-06 to 09, TS-TRIP-03; BR-APP-06 and 07, BR-CASE-03, BR-TRIP-04, BR-AUTHZ-05 and TS-AUTHZ-01 amended; BR-AUTHZ-01 and 08 withdrawn (SRS v3.35, ADR-092 to ADR-095) |
| 0.36 | 31 Dec 2026 | BR-APP-11, BR-CASE-24 to 27, BR-PKD-01; BR-APP-06 and BR-CASE-16 amended (SRS v3.36, ADR-097) |
| 0.37 | 31 Dec 2026 | BR-APP-12, BR-CASE-28 to 32, BR-TRIP-10, TS-PAY-08 (SRS v3.37, ADR-098) |
