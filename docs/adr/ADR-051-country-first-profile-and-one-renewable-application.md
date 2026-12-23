# ADR-051: Country first, one profile, one renewable application with amendments

Status: Accepted for implementation (Ahmad, 17 December 2026, 10:45 to 10:49 UTC in the project chat, 11:05 UTC in the code thread)
Date: 17 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-049 decision 1 (who approves first for citizens of non-members), ADR-049 decision 3 (documents kept after submission), ADR-028 (one-step renewal), ADR-040 decision 3 (unsent uploads)

## Context

Ahmad (10:45 UTC):

> "the first step will always from outside select your country then build a completed profile to that country, after a profile completed, user can submit an application for the selected country if not a member country, if its a member country it will directly go to the citizenship country for approval (considering the system preference we add for this), and the document or profile expiry will be updated based on the approval after the approval granted. build a comprehensive profile that all the country would have their information like address, attachment types ...etc"

Ahmad (10:47 UTC):

> "we will have only one application, and that application could be renewed, and the user could not add another application unless the application rejected"

He agreed (10:49 UTC) to two rules proposed in reply:

1. A country can be added later to the existing application as an amendment. Only the new country decides; existing approvals are untouched.
2. A new application is allowed only when the home country refuses or every chosen country refuses. A country that refused inside an approved application can be asked again through an amendment, after any waiting period that country sets.

Ahmad (11:05 UTC):

> "first selection will be choose your nationality it will list the countries and an extra option as another. after selection it will build the profile in that country. if user choose another the system will ask the user to select the country he will submit the application to it"

What the code did before this ADR (trunk after PR 25 and PR 26):

- A traveller could hold any number of submissions.
- When the traveller's own country published no home approval service, no submission record was created at all.
- A citizen of a non-member country registered at a member's portal and named a primary country separately on each submission, so the two could differ.
- The profile held names, date of birth, nationality, documents and employer, but no address or phone.
- Documents uploaded once for several services were deleted after the submission, and unsent uploads were purged after 7 days.
- Renewal created a new submission for one destination.

## Decision

1. **Nationality first.** Each traveller portal has a public page, *Choose your nationality* (`/start`), that every sign-up starts from. It lists the member countries and *Another country*.
   - A citizen of a member country is sent to their own country's traveller portal and builds the profile there. Their country's home approval comes first, as in ADR-049.
   - *Another country*: the traveller chooses the country they are applying to, among the members that accept citizens of non-members (ADR-049 preference). That country hosts their profile, is part of every application they make, and decides first (role Primary).
   - The page reads the member list and each member's published profile (nationality code, whether it accepts citizens of non-members, its traveller portal address). Each node publishes its portal address from `Node:Programme:TravellerPortalUrl`.
   - The home service already refuses a profile whose nationality is another member's (ADR-031). That rule is unchanged.
2. **One application per traveller.** In the code the application stays the `Submission` with one `DestinationDraft` per country (a decision line). Every submission now creates the record, also when the home country publishes no home approval service.
   - A new application is refused while the traveller has an open one.
   - An application is closed when the home or primary country refused or did not accept it, when it was withdrawn, or when every destination line ended negatively (refused, not accepted, not forwarded, withdrawn or revoked).
   - Applications made before this ADR are counted with the same rule.
3. **Amendment: adding countries.** The traveller adds one or more countries to the open application.
   - A country already in the application with a line that is waiting, in progress or granted cannot be added again.
   - A country whose last line was refused or not accepted can be added again only after its waiting period: `ReapplyAfterDays` in that country's application preferences (country settings, dual control), published in its country profile. Default 0.
   - When the first approval was granted and is still valid, the new lines go straight to their countries. While it is pending they wait for it. When it refused, the application is closed and cannot be amended.
   - Amended lines are paid per country, even in single payment mode: the first approver collected only for the countries known at submission.
   - The same consent, disclosure and document rules apply to each added line as at submission.
4. **Renewal inside the application.** Renewing a granted or expired line adds a new line for the same country and service to the same application, as before but without a new submission. *Renew application* renews every granted or expired destination line at once.
   - The home or primary country approves again only when its approval has expired (its line's validity has passed). The renewal lines then wait for the new first approval.
   - For a citizen of a non-member country whose primary line expired, the primary country must be renewed first or in the same renewal.
5. **Approval validity.** The application shows *Approved until*: the first approval's validity, never later than the expiry of the travel document it was given for. It never changes a document's own expiry and never makes another country's decision automatic. Each country keeps its own validity on its own line.
6. **A fuller profile.**
   - **Contact details:** postal address (lines, city, region, postal code, country) and phone, encrypted in the vault like the employer.
   - A destination receives the address and phone only when its service asks for them (new identity requirement flags `Address` and `AddressRequired`, set in the service definition (JSON view of the Products page)). The node refuses a package without them when its service requires them.
   - **Documents in the profile:** a document uploaded for one or more services (by requirement code, the attachment type) stays in the profile after submission and is reused by later applications, amendments and renewals. Each application still receives its own copy, sent only to that country. The traveller can delete a profile document at any time; copies already sent stay with their applications. Only uploads bound to one service, never sent, are still purged after 7 days.
   - Country-specific items are asked only when that country is chosen. Each destination still receives only what its service asks for.

## Consequences

- Sovereignty is unchanged: each country decides its own line, sees only its own line, and a home country sees only what ADR-037 lets it see.
- A non-member citizen's full profile is hosted by the chosen member. That member must accept the role by its preference; the legal basis is for each government to confirm (open item O27).
- Travellers can no longer open parallel applications to work around a refusal. A refused country can be asked again only through an amendment after its waiting period.
- The home approval case does not list countries added by amendment (it was not told about them). Listed under O27.
- The mobile app enforces the same rules through the same API but has no amendment or *Renew application* screens yet (O27).

## Alternatives considered

- **The home country approves every application, not the profile:** with one application per traveller the two are the same; the coordinator's question was answered by the one-application rule.
- **A profile holding every field every country could ask for, collected up front:** rejected for data minimisation (SRS 12): a traveller would hand over data for countries they never apply to.
- **A new application for each added country:** rejected by Ahmad's one-application rule.

## Amendment (23 December 2026): one Renew action

Decision 4 offered two actions, *Renew application* (every country) and *Renew* on each country's line. They did the same thing at a different scope, and both showed as soon as a country had granted.

- One Renew action on the application, with a tick per country. The API takes the chosen lines; without any it renews all, as before.
- It shows only for countries whose authorisation has expired or expires within 90 days, the same window as the reminder. The API itself has no such limit.
- The phone app renews all the countries that are due; it has no tick per country yet.

This is a recommendation applied for review (assumption A411), not a decision Ahmad made in words.
