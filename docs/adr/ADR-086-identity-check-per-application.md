# ADR-086: A new application and a renewal have an identity check of their own

- Status: Accepted (Ahmad, 29 December 2026, 09:44 and 09:46 UTC; start 09:56 UTC). Decision 5 is assumption A464
- Date: 29 December 2026
- Amends: ADR-051 (one verified profile reused for every application), ADR-083 decisions 1 and 8 (chip read once; drafts)

## Context

Ahmad: "when submitting a new application , user should fill litraly new application with all the identity cycle , face etc".
Until now a verified profile was enough for every later application.

## Decision

1. **A check is used by one application.** The home service keeps when the last check passed and when an application used it. A new
   application, also after a refusal or a discarded draft, and a renewal need a newer check: a new chip read, then the face.
   Without it they are refused with `identity-check-due`.
2. **The same application asks nothing twice**: changing an unpaid draft, coming back later, and adding a country use its check.
3. **The traveller may repeat the check at any time** ("Verify again").
4. **Typed details and documents are filled in** to be confirmed or changed, not typed again.
5. **A repeated check that fails** does not cancel the earlier pass or the authorisations made on it; the new application waits.
6. Every trip keeps its own check (ADR-063, ADR-087).

## Consequences

- Vault migration 0039 adds `identity_checked_at` and `identity_used_at` to the traveller. Existing travellers keep the check they
  have for the application they have; their next new application or renewal needs a new one.
- A passport without a chip goes through the officer's check of the page picture only once per passport; the face is repeated.

## Alternatives considered

- **Empty everything**: more typing errors and no more certainty, because the server compares the details with the chip.
- **A validity period for a check** (for example 30 days): not what was asked, and it can be added on the same two dates.
