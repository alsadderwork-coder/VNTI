# ADR-085: Every action on a case needs the claim

- Status: Accepted (Ahmad, 29 December 2026, 09:47 and 09:48 UTC; start 09:56 UTC). The exceptions in decision 3 are assumption A463
- Date: 29 December 2026
- Amends: ADR-064 (claims, OP items 6, 7 and 15), ADR-063 (trip held for an officer)

## Context

Ahmad: "officer should not be able to take action if did not claim the case", and for supervisors and administrators: "no
everyone should claim". Until now only the decision and the information request asked for the claim. Returning a run to a step,
ending it, the employer change review and the clearance of a held trip worked without it, and a supervisor could resolve a
screening hit on a case of somebody else.

## Decision

1. **The person who acts must hold the claim**, whatever their role. The server refuses with `claim-first`, or `claimed` when
   somebody else holds it; the portal shows the actions only to the holder.
2. **A claim covers the case.** It takes every open task of the case that the person may take. A trip held for an officer opens a
   task of its own. A case without an open task (a run that waits or failed) is claimed through a `case-control` task that
   lives as long as the claim.
3. **Without the claim:** reassign and release (they are how a supervisor takes a case over, with a reason), legal hold,
   requests to another country (their own page), and suspending or revoking an authorisation (their own page, no open case).

## Consequences

- A supervisor who wants to act on a claimed case first reassigns it to themselves. The reason is audited.
- No migration: the tasks use the existing table.

## Alternatives considered

- **Supervisors act without a claim**: refused by Ahmad; two people could act on one case at the same time.
- **A claim per task**: the officer would claim one case several times.
