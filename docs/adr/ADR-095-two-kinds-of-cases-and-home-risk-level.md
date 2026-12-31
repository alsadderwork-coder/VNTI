# ADR-095: Own citizens and foreign applicants are separate, and destinations see the home country's risk level

- Status: Accepted (Ahmad, 30 December 2026, 11:44 UTC, "start" 14:11 UTC). Details marked "assumption" are A494 to A496
- Date: 30 December 2026
- Amends: ADR-049 decision 5 (the risk level is never sent to another country), A187

## Decision

1. **Two lists, two kinds of permission.** "Our citizens" asks whether the country stands behind its citizen; "Foreign applicants" whether it
   lets a visitor in. Each kind has a permission to see and one to decide: `citizens.read`, `citizens.decide`, `applications.read`,
   `applications.decide`. A citizen of a non-member whose first approver is this country is a foreign applicant with the badge "First
   approver".
2. **The service enforces it** on every list, count, search, case, document, claim, decision, trip and notification. A case of the other kind
   answers as if it did not exist. The full-text index does not know the kind, so it answers only people who may see both.
3. **The update keeps everybody's access**: who could see or decide cases gets both kinds; the country takes away what it wants.
4. **The home country's risk level goes to each chosen country** together with its approval: the level only, no numbers, matrix, criteria,
   hits or internal notes. An optional note of the home officer to the other countries goes with it.
5. **The destination shows it in a card of its own**, beside its own risk. It never changes the destination's own assessment, and there is no
   combined level. "Not shared" and "Not assessed" are said as such. This keeps the rule that VNTI has no universal traveller score.
6. **Consent and switch.** The text the traveller agrees to names it, with a new version of the notice. Each country can switch the sending
   off. The level and the note travel sealed for the destination where it publishes a key, and the traveller sees neither.

## Consequences and limits

- It is only sent for the home country's approval of its own citizen, not by a primary country about a visitor.
- Applications sent before this change have no card.
- Whether the law of each country allows it to share the level is not verified (O70). It must be cleared before real data; until then the switch
  exists for a country that may not.
- A later change of the level, or a withdrawal of the home approval, is not sent.

## Alternatives considered

- **Send the matrix or the criteria**: rejected by Ahmad; "level only".
- **One permission and a filter**: rejected; the menu would hide what the address still opens.
