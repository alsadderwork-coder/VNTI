# ADR-034: First-time visitors from non-member countries, verified by the destination

Status: Accepted for implementation (15 December 2026). Ahmad, 11:10 UTC: "okay apply it, but again this should be a step in the dynamic workflow, just like AMAN scanned passport step". The design choices below that he did not spell out are overturnable assumptions (hand-over A81 to A87).
Date: 15 December 2026
Amends: ADR-030 decision 4 ("a non-member national who has never visited a member country is not eligible")
SRS: v1.9

## Context

ADR-030 let a non-member national apply only through the member country they visited last, whose provider ran the KYC. A first-time visitor had no route. Remotely, without a home government behind the traveller, a destination can still establish three things: the passport chip is genuine (Passive Authentication, ICAO Doc 9303), the person holding the phone is the passport holder (selfie with liveness, 1:1 against the chip photo), and the document and name are not on its lists (screening, SLTD through its NCB). It cannot verify fingerprints or iris remotely (no reference), nor detect a genuine passport obtained by fraud. That is how national eVisa and ETA systems treat foreign applicants today.

Ahmad's condition: the destination's check is a step each country places in its dynamic workflow, not fixed logic.

## Decisions

1. **Registration.** A non-member national who has never visited a member registers with the traveller service of the member country they intend to visit first, declaring a first visit (`firstVisit: true` in the personal details). The vetting basis is `firstVisit` (beside `home` and `visited`). That service's KYC provider still verifies the passport and the face for the profile, as for any traveller, and the evidence carries `vettingBasis: firstVisit` so every destination sees that no home or earlier-visit vetting stands behind it (A81).
2. **Workflow step.** A new business activity, `destinationIdentity`, which a country places in its workflow like any other activity:
   - The node opens a verification session with its own country's identity provider (new port `IIdentitySessionProvider`, in the country's `Vnti.Business.<CC>` project) for the document and name in the package.
   - The traveller receives a link on their application ("Verify your identity for <country>") through their traveller service, and completes the chip read and the selfie with liveness in the destination provider's own session. The images and the chip face never pass through VNTI or the traveller service; VNTI keeps outcomes only (CLAUDE.md section 4).
   - The run waits for the provider's signed result (`POST /identity/v1/sessions/result`, HMAC with the node's webhook secret, prefix `identity.`). The result is recorded as the activity's outcome: passed when every reported check passed, failed when any failed, review otherwise. An officer decides on review and failure, as for every activity (automation never refuses).
   - It cannot run inside a parallel branch (it waits, like payment).
3. **Branching on the basis.** A new branch condition, `firstVisit`, is true when the applicant's vetting basis is `firstVisit`. A country places the step behind it to check only first-time visitors, or without it to check everyone (FR-KYC-010, destination may also vet). The policy can also read the activity through `activityPassed` rules. Nothing outside the workflow forces the step (A82).
4. **Lower assurance, by default.** Each node's programme settings say what a first-time visitor may get (`Node:Programme:FirstVisit`):
   - `Accept` (default true): false refuses first-time visitors at intake.
   - `FastTrack` (default false): a grant to a first-time visitor carries no fast-track lane entitlement, even when the product offers it.
   - Lane enrolment products refuse first-time visitors unless `FastTrack` is true.
   The authorisation records `FirstVisit`, and border verification says "first arrival: confirm the person against the passport; capture fingerprints if your law requires" (A83).
5. **Upgrade after the first crossing.** When the destination's border feed records an entry (not a reversal) against a first-visit authorisation, the node clears `FirstVisit` on it and tells the traveller's service (`Traveller.FirstEntryRecorded.v1`). If that service belongs to the country entered, the traveller's basis becomes `visited`, which is ADR-030's rule from then on. If the traveller entered another member first, the basis stays `firstVisit` and the service records the entry; moving the account to that country is not built (A84, A85).
6. **Simulator.** The simulators host a synthetic identity session page and API (`/identity/v1/...`) with pass and fail outcomes and outage switch `identity`.

## Consequences

- A first-time visitor can apply. Destinations that do not want them place no step and set `Accept: false`, or refuse through an officer.
- The destination's provider sees the traveller's face and chip, under that destination's law and contract; VNTI does not.
- Two KYC passes may happen for the same person (the traveller service's for the profile, the destination's in the workflow). Accepted: they answer different questions (profile identity, destination assurance).
- The step follows the idea Ahmad named (a document step a country places in its workflow); it waits for the traveller and the provider asynchronously. No AMAN code is reused.
