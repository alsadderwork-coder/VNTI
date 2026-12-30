# ADR-091: A page on the local stack that deletes a traveller, outside the product

- Status: Accepted (Ahmad, 30 December 2026, 09:24 UTC; agreed 09:25 UTC). To be removed before a real deployment (O69)
- Date: 30 December 2026
- Relates to: ADR-089 decision 9 (cases are always kept), which stays as it is

## Context

One passport belongs to one profile, and a person has one application. To test the registration again with the same real person the
whole stack had to be reset, which also deletes the CSCA, the CRL and the register entries.

## Decision

1. **A page of the simulators**, http://localhost:5300/test-data, lists the travellers and deletes one with everything: the profile
   database of the home country and the case database of every country on the stack. The simulators are not part of a real deployment,
   so the product gets no delete function, no permission and no setting for it.
2. **The rows are found by following the foreign keys** from the account, and from the cases that carry the traveller's subject id or
   application id. A table added later is included by itself. Waiting messages about the traveller and the stored files go too.
3. **Decisions, case events and payments are protected against deletion** by database triggers. The page switches the triggers off for
   its own transaction only, as the owner of the local databases. A deployed service has no such right.
4. **Kept**: the audit logs (a missing line breaks the chain), the civil register, CSCA and CRL, and the e-mails in the simulated mailbox.
5. **Development only**: the simulators refuse to start with the page switched on in any other environment, and the hosted demo
   switches it off.

## Consequences and limits

- The page has no sign-in, like the other simulator pages. Anyone who reaches port 5300 of the laptop can use it.
- A border crossing or booking that matched no authorisation is not linked to a person and stays.
- With the OpenSearch profile on, the search index keeps the deleted entries until it is rebuilt.
- With operator collection on, the operator service keeps its payment records.
- An access token of the deleted account works no longer than its lifetime; sign out in the app before deleting.

## Alternatives considered

- **A button in the officer or traveller portal**: rejected; it puts a delete function into the product, next to decisions that must be kept.
- **The traveller's own deletion request** (FR-AUD-007): not enough; it keeps the cases, and the passport stays known.
- **Allow the same passport twice on test stacks**: rejected; tests would then run without the rule they should test.
