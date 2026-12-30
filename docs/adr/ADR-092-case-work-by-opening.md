# ADR-092: A case is claimed by opening it, checks can run again, an answer shows as "Resubmitted"

- Status: Accepted (Ahmad, 30 December 2026, 11:48 to 12:19 UTC, "start" 14:11 UTC). Details marked "assumption" are A477 to A482
- Date: 30 December 2026
- Amends: ADR-085 (claim by a button), ADR-045 (return to a step, termination), ADR-089 (lines of an application)

## Context

Officers claimed a case with a button and kept it for hours. "Return to a step" asked an officer for the technical name of a
workflow step, and "Stop the workflow" ended a case without a decision. After an answer of the traveller neither side saw that one
had come, and the home service accepted a second answer to the same question.

## Decision

1. **Opening a case claims it**, when it waits for an officer, nobody holds it and the person may decide it. The page asks for this with
   a request of its own (`POST applications/{id}/open`) after it is shown, so a link preview claims nothing. Who may supervise opens a
   case without claiming and keeps the "Claim" button. Everything else of ADR-085 stays.
2. **A claim ends 30 minutes after the last activity.** Typing and scrolling count (`POST .../activity`, at most once a minute). The page
   warns before the end. The period is a country setting in minutes. A country that never changed the old default of 8 hours gets 30
   minutes; one that chose its own hours keeps them.
3. **Opening another case lets go of the earlier one** when nothing was done on it.
4. **The claim stays in PostgreSQL**, because it is checked in the same transaction as the decision, and Redis is optional.
5. **"Run the checks again" replaces "Return to a step"; "Stop the workflow" is removed.** The officer gives a reason and picks no step. The run
   starts at the step the designer marked as first check, else at the first check on the path, leaves out payment and questions to the
   traveller, and always ends at an officer, never at an automatic decision. It also works on a run that failed or hangs; a check that
   fails again is shown as not completed. A hit the officer resolved stays resolved while nothing changed.
6. **"Resubmitted"** is shown to both sides from the answer until the country decides or asks again. It is derived from the time of the
   answer; the stored status and the workflow do not change. The officer who asked is notified.
7. **One answer to a question.** A second one is refused with `already-answered`. The traveller can read the question and the answer back;
   the home service keeps them encrypted.
8. **Grant opens with the reason "All requirements are met"**, only when no check failed or is missing, every rule is met and no hit is open.
   Refuse never opens with a reason. There is a second standard reason, "Approved after officer review". A country can switch it off.

## Consequences and limits

- Migrations Node 0062 and Vault 0041. No reset.
- Roles that decide cases get the permission `workflow.control`, because running checks again belongs to the officer who decides.
- The read-back shows the names of the requested documents, not the names of the files.
- An answer sent before this change cannot be read back.

## Alternatives considered

- **Claim in Redis with an expiry**: rejected; a lost cache would let two people decide.
- **Rename "Stop the workflow"**: rejected by Ahmad; a supervisor reassigns or releases instead.
- **A new stored status for "Resubmitted"**: rejected; running cases and decision rules would have to change.
