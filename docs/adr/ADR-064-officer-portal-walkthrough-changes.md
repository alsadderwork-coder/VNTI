# ADR-064: Changes agreed in the officer portal walkthrough

Status: Accepted for implementation (Ahmad, 18 December 2026 11:49 UTC to 19 December 2026 09:11 UTC, thread "Explain officer portal pages"; 09:11 UTC "now you can start new thread to implement the changes"). Details marked as assumptions are A280 to A299 and can be overturned.
Date: 19 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-039 (government portal), ADR-041 (trips), ADR-049 (case handling), FR-MOV (section 6.12 of the SRS)
Related: ADR-065 (home attestations removed), ADR-066 (direct country requests), ADR-067 (workflow connections), ADR-068 (activity catalogue, blocks, export, new workflow and new service)

## Context

Ahmad went through the government portal page by page and said explicitly which changes go on the plan (project file `plans/officer-portal-planned-changes.md`, 32 items). The agreed behaviour for testers is `docs/requirements/VNTI-BRD-002-government-portal.md`. This ADR records the items that are not large enough for their own ADR; items 19, 25, 26 and 28 to 31 have their own.

## Decision

Lists and queue

1. Item 1: every list page has a From/To range of the country's local days, default the last 30, at most one year, From not after To, neither after today. The API checks the range again and answers 400 (`DateRange` in Vnti.Core).
2. Items 2 to 5: the Applications queue searches by application number, passport number and name, all exact. Passport and name go through keyed (HMAC) lookups because the stored values are encrypted; every search is audited. Views My cases, Unclaimed and All; Claim next takes the first unclaimed case in queue order under a row lock (`SKIP LOCKED`), so two officers never get the same case. Risk column; server sorting from an allow-list.
3. Items 6 to 8 and 15: a decision, an information request or a screening hit resolution needs the officer's claim (409 otherwise). A supervisor can release or reassign any claim with a reason; a claim idle for the country's number of hours (default 8) is released by the job. Staff are shown by display name, never by account id.
4. Item 10: the portal checks permissions, never role names.

Case page

5. Item 9: the destinations waiting for this country's first decision are a warning banner under the header.
6. Item 11: each country chooses its screening workflow in Settings. At receipt the node puts a copy of it in front of the service's workflow and stores the combined workflow on the case, so later changes to either do not change a running case.
7. Item 12: findings show the rule's plain-language name in English and Arabic, the code on hover.
8. Item 14: two layouts, single page (default) and tabs; the choice is kept in a cookie.

Trips and movements

9. Item 16: "Movements" becomes "Trip clearances" with two tabs. "Coming to us" lists this destination's trip clearances only. "Our travellers" lists the clearance requests of this country's profile holders to every destination with status only, never the destination's reasons; it needs the permission `profiles.trips`, every view is audited, and the traveller's consent text says so. Movement compliance (discrepancies, stay counting, grace days, extensions, the movement summary for other countries) is removed: overstay is the immigration system's business. The border entry event intake stays, because it confirms partially verified travellers on first entry (ADR-061).

Authorisations

10. Items 20 to 24: Suspended is its own status for the traveller. Suspend, revoke and reinstate take a reason from the country's list (English and Arabic) and an optional staff note. A suspension may end on a chosen local day; the job reinstates it and notifies the traveller. A revocation is a request that a second supervisor approves; a revocation by the national system is applied at once. The list has the date range, the exact searches of item 2, a status filter and traveller name and passport columns.

Workflow

11. Item 27: workflow facts `applicant.age`, `passport.expiresOn` and `passport.monthsValidLeft`, computed at receipt, or at the arrival date for a trip clearance.
12. Item 32: an automated grant step names its own fallback step (`else`) for a case where not every finding is satisfied. Older definitions without it keep going to the first officer task.
13. Unchanged: automation may grant but never refuses; only a person refuses (SRS v1.2 rule, confirmed 19 December 09:09 UTC).

## Consequences

- Node migrations 0044 to 0047; the local stack needs a reset.
- SRS v3.6: section 6.12 movement compliance requirements FR-MOV-008 to FR-MOV-015 are withdrawn; new section 6.19.
- The Movements API endpoints and the home service's movement summary are gone; nothing outside VNTI used them.
