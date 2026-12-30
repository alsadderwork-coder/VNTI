# ADR-090: The officer's case page shows the whole case in one view

- Status: Accepted (Ahmad, 30 December 2026: design agreed 08:01 UTC, "start" 08:04 UTC). Details marked "assumption" are A472 to A476
- Date: 30 December 2026
- Amends: OP item 14 (choice between a single page and tabs, BR-CASE-08), which is withdrawn

## Context

The case page showed its parts one below the other, or behind tabs. On a wide screen most of it was empty and the officer had to
scroll or switch to compare. Several facts the node already holds were never shown: airline events, bookings, border crossings and
the status history of the authorisation. Ahmad gave two reference pages and agreed a design with twelve cards.

## Decision

1. **One page, twelve cards**: Applicant, Travel documents, Employment, Country rules, Identity checks, Security screening, Answers and
   questions, Files and finances, Risk level, Decisions, History, Travel. Above them the header, the steps of the case and a banner with
   the points that need the officer; each point leads to its card. The action bar (ADR-089) stays at the bottom. The choice between
   single page and tabs is removed.
2. **Nothing empty is shown.** A card without data is left out, and so is a field without data.
3. **The layout follows the width of the page**, not of the screen: three columns, two, or one on a phone.
4. **Travel** has one line per trip. The records of this country's own feeds (bookings, airline events, border crossings) stand on the
   trip they belong to: an entry, booking or airline event within three days of the declared arrival, an exit on the stay that the
   latest entry began. A journey nobody declared has its own line. This is for reading only: nothing is counted or judged from it, days
   of stay are not calculated (OP item 16), and an airline event is not proof of a crossing (FR-MOV-004). The only number is the
   entries used, which the node already keeps for the entry limit. Served by `GET applications/{id}/travel` (`applications.read`).
5. **The risk matrix is kept with the assessment** (`risk_grid_json`): size, level of each cell and labels, as they were on that day. A
   later change of the matrix does not redraw an old case. It is this country's own level (ADR-055); no level or score of another
   country is shown, and there is no overall score.
6. **The earlier employer is kept when the traveller changes it** (encrypted, at most 20), so that the officer who reviews the change
   sees what it was. It is removed together with the content of the case where a period is set.
7. **The status history of the authorisation** (issued, suspended, reinstated, revoked) is part of the History card.
8. **Evidence, findings and outcomes stay apart** (CLAUDE.md section 5): identity checks show result and confidence, country rules show
   an outcome per rule, risk shows this country's level. How a check was done (method, quality, expiry) opens on a click.

## Consequences and limits

- Migration Node 0061 adds two empty columns. No reset.
- Cases assessed before this change have no stored matrix: they show the level and its reasons without the grid.
- Employers replaced before this change are not known.
- A country that connects no airline or border feed sees only the declared trips.
- A booking reference comes from the country's own feed. The one a traveller types for a trip still never reaches the country (ADR-063).
- The traveller portal and the app are not changed: they have no such page.

## Alternatives considered

- **Keep the tabs as an option**: rejected; two layouts to maintain, and tabs hide what the officer has to compare.
- **Draw the matrix from its current version**: rejected; the picture could contradict the level that was recorded.
- **Work out days of stay**: rejected; withdrawn by Ahmad (OP item 16).
