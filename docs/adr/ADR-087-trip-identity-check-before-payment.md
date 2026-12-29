# ADR-087: A trip checks the identity first, then takes the payment, then goes for clearance by itself

- Status: Accepted (Ahmad, 29 December 2026, 09:55 UTC: "when adding a trip it should call the KYC identify before the payment";
  start 09:56 UTC)
- Date: 29 December 2026
- Amends: ADR-074 decisions on the order of the entry right and the trip, ADR-063 (Get clearance)

## Context

A nationality that needs an entry right had to buy it first; only then did the trip form with its identity check open. Somebody
whose check failed had already paid a fee that is not refundable (ADR-084). No extra data sharing is needed to turn this
around: the traveller's own country makes the check, not the destination.

## Decision

1. **Order**: the trip's details with the entry type, the identity check, the payment only when an entry right is needed and
   none is held, then clearance.
2. **A failed check stops there.** No entry right is asked for and nothing is paid. The route that asked for an entry right without a
   trip (`POST /api/traveller/entry-rights`) is removed, so there is no way around the check.
3. **The trip waits** in its own state, `WaitingEntryRight`, with its selfie. The destination gets the request for the entry right
   (application, type) and nothing else about the trip. When it reports the right as issued, the home service sends the trip in the
   same transaction.
4. **The wait ends**: the right is not issued (`entry-right-refused`), or the departure passes first (`entry-right-late`). The trip then
   shows "Action needed" with that reason and the traveller gets a message.
5. **Nothing is paid twice.** One trip per country waits at a time. A trip added after one was removed or was too late joins the
   request of the same type that is still under way. A right with entries left is used without a payment; the trip still has its
   own check.
6. Officers of the traveller's country see the state in "Our travellers"; the destination does not have the trip yet.

## Consequences

- Vault migration 0040 (state and `entry_right_id`). No change to the messages between countries, no reset.
- The check can be up to the clearance window old (168 hours at most) when the trip is sent.
- On the web the provider's capture page is another site. The details wait in the browser tab's session storage and the trip is sent
  when the traveller returns.
- Found on the way: the number of an entry right was made from the start of its id, which is the time. Two rights of a country
  asked within about a minute got the same number, and the second stayed "Requested" for ever. It now uses the random end.

## Alternatives considered

- **Check, pay, check again before sending**: a second selfie for the same trip, without a decision that asks for it.
- **Tell the destination of the trip at once and let it wait there**: it would hold a trip that may never be paid.
