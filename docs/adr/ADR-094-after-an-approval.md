# ADR-094: Suspend, reinstate and revoke on the application and the trip, by country rules, and the traveller is told

- Status: Accepted (Ahmad, 30 December 2026, 13:22 to 14:07 UTC, "start" 14:11 UTC). Details marked "assumption" are A490 to A493
- Date: 30 December 2026
- Amends: ADR-064 decision 10 (every revocation needs a second supervisor), FR-OPS-009, AT-080, BR-AUTHZ-05

## Decision

1. **The page Authorisations is removed.** Its actions are on the application page and the trip page, with the text "This stops every trip
   on this approval". Its address leads to Applications, which also finds an authorisation number.
2. **Buttons follow the status**: active shows suspend and revoke, suspended shows reinstate, change and revoke, revoked and expired show none.
3. **Who may do what is a country setting**, per action and separately for officers (`applications.decide`) and supervisors
   (`authorisations.manage`): not allowed, needs a supervisor, at once. Defaults: an officer suspends at once, may not reinstate, and asks
   for a revocation; a supervisor does all three at once. The service checks the rule at every action. At least one of the two must be able
   to revoke.
4. **A waiting request** shows "Waiting for supervisor approval" on the application. The approval itself stays as it is until a supervisor
   agrees, so airlines, the border and the traveller see no change. The supervisors get a notification. Nobody agrees to their own request,
   except a supervisor who may take the same action alone today.
5. **The traveller is told** of all three, and of the end of a suspension: an e-mail in English and Arabic, and a message on the applications
   page and the application, web and app. A request that waits tells the traveller nothing.
6. **A coming trip under a suspended or revoked approval loses "Clear".** After a reinstatement it is checked again.

## Consequences and limits

- One person can end an approval by default. Every action has a reason and is audited; a country that wants two people sets it.
- There is no push message on the phone; it needs a push service (offered, not built).
- A change of the rules does not touch requests that already wait.

## Alternatives considered

- **Merge the page into Trips**: rejected; an approval exists without a trip and one approval has many trips.
- **Rename to Hold and Unhold**: withdrawn by Ahmad.
