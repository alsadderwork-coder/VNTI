# ADR-097: One case page without empty space, one person for the trust store, and the findings of 31 December

- Status: Accepted (Ahmad, 31 December 2026, 08:22 to 09:24 UTC, "start" 09:32 UTC). Details marked "assumption" are A505 to A513
- Date: 31 December 2026
- Amends: ADR-090 (case page), ADR-092 decision 1 (who claims by opening), ADR-057 and FR-ID-016 (approval of certificates), ADR-063 and
  ADR-093 (trip form), ADR-028 and ADR-051 (employer, address and phone), ADR-096 decision 6 (chip guide)

## Decision

1. **Opening claims for everyone who may decide**, supervisors and administrators too, for cases and trips. Leaving the page frees the
   case at once when nothing was done on it. The page tells the service which activity it last knew, so a second tab, or a colleague who took
   the case meanwhile, keeps it.
2. **The home country always gets employment, address and phone** with the application, and the consent text names them (new version of the
   notice). The traveller must give them before applying, web and app; someone without work states that. Other destinations still get them only
   when their service asks.
3. **The case page has one wide column of full-width cards** that are only as tall as what they show, and a narrow one with the risk level,
   the home country's level, the decision and the history. The history scrolls inside and is never longer than its entries.
4. **"Checks and rules" is one card** in place of four. Each check stands once, grouped Passport, Person, Security, Other rules, with its
   result and this country's rule in separate columns, what was found in plain words, and the technical detail behind a click. A group with
   something to review comes first. Nothing is added up: result, finding and decision stay apart, and there is no overall score.
5. **No band of points at the top.** The points are marked where they stand; the count in the bottom bar leads to the first.
6. **New application or Renewal** is shown on the page and in both lists, and can be filtered. A renewal's Decisions card names the approval
   before it. The home approval of a renewal is now linked to the home approval before it; it was not.
7. **An own citizen's page** always has the employment card, and a Travel card with the countries applied to and whether they wait for this
   decision, were sent the application, or were not. Trips to those countries, and what they decide, are theirs and are not shown.
8. **One person puts a CSCA certificate in use.** Before that the page shows country, fingerprint, validity and source to compare. The checks
   stay (CA certificate, no duplicate, CRL signed by that CSCA), as do the audit and the withdrawal. The other holders of the permission get a
   notification. What a **scheduled** pull finds was looked at by nobody, so it waits until one person puts it in use, whoever that is.
9. **The trip form has dates without a time**, side by side where there is room, "Flight Number / Sailing Number" and no airline field. Today
   counts by the traveller's own calendar. A trip that waits ends after the day of departure.
10. **Chip messages say what the phone knows:** no chip found; another chip; the details do not open the chip; found but not opened (details or
    position, the phone cannot tell); contact lost after it opened. Refused details do not count as a failed read; after three refusals the
    photo of the page is offered. Step 1 of the guide shows both ways to enter the details.
11. **A broken connection to the face service never closes the app.** It shows the message with "Try again", as does every other unexpected error.

## Consequences and limits

- **Risk of decision 8, told to Ahmad:** a false CSCA makes forged chips verify as genuine, and now one account is enough to add one. What
  remains is the fingerprint to compare, the notification to colleagues, the audit and the withdrawal. The rule applies to people with the PKD
  permission too: what they pull by hand or upload is in use at once, without the comparison page, because a file may hold hundreds.
- Applications from before this version have no New or Renewal mark in the lists, and the employment and contact fields of an own citizen say
  "Not received".
- The state of the countries on an own citizen's page is derived from this country's decision, not asked from them.
- The notification goes from the home service to its own node only; it holds who, how many and which issuing states.

## Alternatives considered

- **Claim by opening for officers only, or as a country setting**: offered to Ahmad; "everyone" chosen.
- **Fill the short cards with more text**: rejected; the empty space came from equal column heights.
- **Keep two people for certificates**: rejected by Ahmad.
