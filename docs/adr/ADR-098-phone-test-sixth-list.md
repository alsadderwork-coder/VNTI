# ADR-098: Fewer words in the traveller app, cities, trips on their own page, a card with two sides, terms, and the time to decide

- Status: Accepted (Ahmad, 31 December 2026, 11:50 to 14:15 UTC, "agree start" 14:21 UTC). Details marked "assumption" are A514 to A528
- Date: 31 December 2026
- Amends: ADR-074 and ADR-087 (trips), ADR-082 (card page), ADR-073 (shared content), ADR-090 and ADR-097 (case page), ADR-050 (seed files),
  ADR-053 (home approval workflow), ADR-076 (consent text)

## Decision

1. **Bottom bar:** only the open page has its word, in a pill; the other pages are bigger icons. No long press. Screen readers read every
   name. App (Android) and the phone view of the web portal. iOS keeps the system's own bar.
2. **Address:** country, city, line 1, line 2, region, postal code, phone. The city stays closed until a country is chosen. A member country
   keeps its own list "cities" in its lookup library; it travels with the country's profile message, and `GET /cities` gives all lists. "My city
   is not in the list" opens a text field and is kept with the address. Other countries: the city is typed. The service checks the choice.
3. **Menu numbers for officers:** "Our citizens", "Foreign applicants" and "Trips" show how many wait for this person: free, or claimed by
   them. Red when one is past its time to decide.
4. **The time to decide** stands still while the traveller has to answer. When its last quarter begins, the officer who holds the case and
   the supervisors get a notice; when it is over, the supervisors get one more. Each notice once. Nothing is ever decided by itself.
5. **Case page:** the history shows the last steps in plain words and "Show more"; the page no longer runs under the bottom bar. Files show a
   small picture of the first page or the photo. It is made by the service, kept encrypted beside the file and removed with it. Seeing it is
   not recorded as opening the document; opening is.
6. **"Request information"** is possible on every home approval again; the seeded workflow did not list it.
7. **The seeded country rule for the face no longer asks for a picture quality.** The face service reports none, so the rule asked for a
   review of every traveller. Liveness, match and confidence stay.
8. **A cancelled trip is told to the destination.** Both sides keep it as Cancelled. Before, the destination went on seeing it.
9. **Trips:** Upcoming and Past as tabs, the dates as the main line, the form on its own page ("New trip", also on every approved country of
   the application). A bin with a question replaces the word "Remove" there and at names, documents, passports and credentials.
10. **Card:** a front with photo, flag and nationality, the name in the order of the passport, number and end; a back with the countries by
    name and their end. A button turns it. Nothing of it is repeated below. The printed card has the same design.
11. **An end date is the same day everywhere.** An approval ends at 23:59:59 UTC; pages showed that in local time, which was the next day in
    the Gulf. End dates of cards, approvals and renewals are now shown in UTC.
12. **Terms:** one short consent line with links to a terms page. The text comes from the operator portal. Its version changes only when the
    text changes. The version agreed to is stored with the consent; if a new text was published meanwhile, the application is refused with
    `terms-changed` and the traveller reads and agrees again.
13. **Texts that only explain are removed** in web and app. What stays: errors, reasons, amounts, "not refundable", what the traveller must do.
14. **Application page:** "Add a country" at its end, or "You have applied to all member countries", and when renewal opens.
15. **A changed seed file reaches a running stack** as a new version of the service, only when nobody else touched that service. Lookups added
    later have their own seed files.

## Sources and new parts

- City names: GeoNames, CC BY 4.0, by population, through the npm package `all-the-cities`, main cities only. **Arabic city names were added
  by hand** and are not from an official source.
- Flags: flag-icons 7.10.0 (MIT), kept as pictures in the repository; nothing is downloaded at run time.
- **New dependency:** PDFtoImage 6.1.0 (MIT; uses PDFium and SkiaSharp), because nothing in the project could draw a PDF page.

## Consequences and limits

- PDFium is native code that reads files from travellers inside the case service. The size is checked first, two are drawn at a time, and a
  broken file gives an icon. It is not run in a separate process (O74).
- The terms are **demo text** and marked as such until the operator publishes a text checked by a lawyer (O75).
- The pass in Google Wallet keeps country codes, because the services have no country names. A pass saved before stays as it was.
- A city whose start or end date passes takes effect when the country's profile is next sent.
- The list of trips holds the 100 latest by arrival.

## Alternatives considered

- **Bottom bar with short words under every icon (G1)**: recommended first; Ahmad chose G2.
- **All cities of the world**: rejected by Ahmad; the member country knows its cities.
- **Refuse or approve by itself when the time is over**: rejected; a decision is a person's.
- **An own quality score for the face picture**: rejected; a made-up number is no evidence.
