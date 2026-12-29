# ADR-079: The app and the traveller portal follow the same flow; passports without a chip; traveller passwords

- Status: Accepted for implementation (Ahmad, 25 December 2026: "the business flow should be exact on the mobile and the
  web"; the picture of a passport without a chip "will be sent to the reviewer"; "any changes in the traveller portal ,
  should be reflected on the mobile also"; then "Start")
- Date: 25 December 2026
- Amends: ADR-078 decisions 1, 2 and 8 (what the first screens ask, where a test build finds the services), ADR-063 item 9
  (the passport picture never leaves the phone: not for a passport without a chip), ADR-074 (the app now follows it)
- Closes: O31, O44, O46; the chipless part of O52

## Context

The app had its own older flow: countries ticked one by one with a fee and documents each, the traveller's own country among
them, no guided application, no entry rights, no data page, English only. A passport without a chip could not be used at all
in the app, against BR-PRF-10. In the portal a menu could stay visible after a session ended, because it depended on cookies.

## Decision

1. **One flow, one set of texts.** The app has the portal's five steps, applications, trips with entry rights, card, data
   page and settings. Its texts are generated from the portal's messages (`npm run app-texts` writes `web.en.json` and
   `web.ar.json`; `npm run check` fails when they are out of date); only what exists in the app alone has texts of its own.
   The rules of the forms and of the flow are in `Vnti.Wallet.Core`, without a screen, and unit tested.
2. **Standing rule.** A change to the traveller portal is also made in the app in the same pull request, with the same fields
   and checks, or the pull request says why not. It is in CLAUDE.md.
3. **The server says what the menu shows.** `GET /api/traveller/session` answers whether the session is valid and whether an
   application was sent. Signed out: public pages only. Before the first application: the guided application, the member
   countries, Your data and settings. After it: everything. A page that needs a session returns there after sign-in.
4. **Travellers' passwords have 8 characters, with upper case, lower case, a number and a symbol, for now.** Staff keep 15.
   The last step before deployment restores 15 for travellers (O57). NIST SP 800-63B-4 section 3.1.1.2 asks for 15 when the
   password is the only factor and forbids composition rules, so neither half of the present rule follows it.
5. **A passport without a chip goes to an officer.** The traveller says that the passport has no chip and adds a picture of
   its page (JPEG or PNG, up to 3 MB). The live face check still runs. The profile then waits (`DocumentReview`) for an
   officer of the country that holds it, who compares the picture, the typed details and the live photo, and accepts, asks
   for a new picture, or refuses with a note. Acceptance is recorded as an officer's check, never as a chip check.
   Destinations receive "no chip" and that check; they do not receive the picture. A country that requires a chip
   (BR-PRF-13) still refuses.
6. **The picture is kept only while it is needed**: encrypted in the home country's vault, removed when the officer cannot use
   it, when the passport is refused, replaced or removed, and with the profile. Each opening by an officer is audited.
7. **Payment opens inside the app** and returns to it; the app then says that the payment is being confirmed and asks the
   service until it is. The page belongs to the payment provider; the app reads nothing from it.
8. **An application may name up to 50 countries** instead of 10: with all members ticked at first, a network of 19 would
   already have been refused.
9. **English and Arabic in the app**, right to left included. It starts in the phone's language; a button on the first screen
   and in Settings changes it.

## Consequences

- A picture proves far less than a chip. Someone with a forged passport can say that it has no chip. That is why the officer
  sees "No chip read" on the case, why every destination sees it too, and why a country can require a chip.
- The officer compares the live photo with the picture. Where the country has the face service, it also compares the selfie with
  the photo on the page and the officer sees the result (corrected 29 December 2026; the traveller sees that photo, ADR-083).
- Some payment providers refuse pages inside an app or need the camera for 3-D Secure. This was tried with the simulator only
  and must be tested with each country's real provider (O58).
- Added afterwards: the country's colours and the Potential countries page (ADR-080, closes O59).
- The iOS app is not delivered (O16).
- `scripts/android-stand-in.json` holds recorded answers with synthetic data; it has to be recorded again when the
  services' answers change.
