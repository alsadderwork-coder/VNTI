# ADR-093: Trips have their own page and queue; Country settings in tabs, with the trip workflow

- Status: Accepted (Ahmad, 30 December 2026, 12:36 to 14:09 UTC, "start" 14:11 UTC). Details marked "assumption" are A483 to A489
- Date: 30 December 2026
- Amends: ADR-041 (trip path of the application workflow), ADR-063 (trip clearance form), ADR-087, BR-TRIP-04

## Context

A trip opened the whole profile. A trip with a finding was answered to the traveller at once and no officer saw it. The Trips list
searched the day of the request and accepted no future day. A passport replaced after a clearance left the trip "Clear". The trip ran a
part of the workflow the application was approved under, and with a workflow per nationality it could start at the wrong step.

## Decision

1. **A trip with a finding waits for an officer**, who clears it or confirms the finding with a reason, under the claim. The traveller sees
   "Being checked". Without a decision before the arrival day it reads "No answer in time", which is never a refusal. A trip without a
   valid approval is answered at once, because an officer cannot change that by clearing it.
2. **A page for each trip** (`GET trip-clearances/{id}`): photos, passport, travel, what needs the officer, approval and entry right, earlier
   trips and crossings, fines. Not documents, employment or answers; those are behind "Open the full case".
3. **The list searches by arrival day**, today to one month ahead, past and future days, at most one year. Trips that need an officer come
   first, whatever the days say.
4. **Fines stay with the immigration system.** When a country names a connection, VNTI asks whether the person has unpaid fines in that
   country, keeps the answer (none, unpaid, not checked), and collects nothing. Unpaid fines send the trip to an officer. "Not checked"
   does not. No country ever sees another one's fines. Off by default.
5. **The trip form shows the passport of the approval, locked**, with a required box "I will travel with this passport". The service refuses a
   trip without it and keeps the time. An expiry before the arrival day stops the form.
6. **A replaced passport takes the clearance away** ("Passport changed, ask again"), and so does a suspended or revoked approval (ADR-094).
7. **The trip workflow is chosen in Country settings**, a published block like the screening workflow. It is copied onto the run when the trip
   starts. A trip workflow may not take a payment, issue a card or start an identity session. Without a choice the trip path of the
   application's own workflow runs, now read from the workflow that this case follows (this corrects the fault above).
8. **Country settings in six tabs**: who can apply, cases and decisions, checks and risk, other countries, portal look, general. One version,
   one save, a second administrator activates, as before. The application workflow is shown there with a link and not chosen there.
9. **Menu names**: "Pre-clearance" becomes "Service setup", "Trip clearances" becomes "Trips".

## Consequences and limits

- The answer about fines needs a connection of the country to its own system. None is confirmed for any country (O71); the
  simulator answers with synthetic data.
- Finding codes reach the traveller with "action needed"; the officer's text does not.
- A trip that started before this change keeps the path it started with.

## Alternatives considered

- **Keep fines out completely**: rejected by Ahmad; asking is allowed, owning is not.
- **A QR code or the card number as the key for airlines**: rejected by Ahmad (item 42); the passport stays the key.
- **Choose the application workflow in the settings too**: rejected by Ahmad; it belongs to the version of the service.
