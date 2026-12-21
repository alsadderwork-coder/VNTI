# ADR-072: Lookup library (Workflow > Lookups)

- Status: Accepted for implementation (Ahmad, 21 December 2026 10:47 and 10:48 UTC: "we should change it to match aman page and code base")
- Date: 21 December 2026
- Related: ADR-042 (questions and lookups), ADR-059 (forms library), SRS 6.25 (FR-OPS-042 to FR-OPS-046)

## Context

A form's list control ("Options from lookup") and a service's choice question took their options from lookups defined
inside each service version (ADR-042). The forms builder offered every lookup the country's services happened to
define, and there was no page that showed or managed lookups as such. Ahmad asked for lookups to work like the
reference platform's System > Lookups page: one library per deployment, each lookup with its items, items retired
rather than deleted, export and import.

## Decision

1. Each node keeps a lookup library: `country_lookup` (code, name per language) and `country_lookup_item` (code,
   label per language, sort order, active from, active to). Node migration 0056.
2. Items are never deleted. "Retire now" sets the end of the item's active window to now; clearing the end date brings
   it back. An item keeps its code: answers store it. A lookup keeps its code: forms and questions name it.
3. Codes keep VNTI's existing lookup format (lower-case letters, digits and '-', starting with a letter) so existing
   services and forms keep working. Item codes keep the existing option format.
4. Names and labels are language-keyed (LocalText), so a country can add more than English and Arabic. English is
   required, as for service content.
5. When a service version is submitted, every lookup it names (its own lookups, its choice questions, the list
   controls of its copied-in forms, and the trip `purpose` list) is copied in from the library with its active items,
   as forms (ADR-059) and blocks are copied in. A lookup the library lacks keeps the service's own copy. A published
   version never changes when the library changes; the change reaches the next version.
6. An officer's information request that carries a library form takes the library's active items when it is sent.
7. Export gives a JSON package (format 1) of one lookup or all, with retired items. Import checks the whole package
   first; an existing lookup is skipped unless "overwrite" is ticked, and then its name and the items in the file are
   replaced while items the file lacks are kept.
8. The page is Workflow > Lookups in the government portal: the lookups on the left, the chosen lookup's items on the
   right. It needs `products.manage`, the same permission as the forms library.
9. Seed files put their service's lookups into the library (seed part `lookups`, before blocks and products).

## Differences from the reference page

- Permissions: the reference has separate view, create, edit and search permissions; VNTI uses `products.manage`
  (assumption A361).
- No dual control, as in the reference; every change is audited (A362).
- Dates are whole UTC days on the page (A363).

## Consequences

- The service editor's own Lookups section stays for older versions; a library lookup of the same name replaces it at
  submission, and the editor says so.
- Lookups are still not part of the workflow export file (open item, unchanged).
