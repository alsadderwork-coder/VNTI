# ADR-088: The Applications page lists applications; sign out is on every page of the app

- Status: Accepted (Ahmad, 29 December 2026, 09:37, 09:40 and 09:52 UTC; start 09:56 UTC). The waiting actions on the card are
  assumption A465
- Date: 29 December 2026
- Amends: ADR-079 (menu and pages of the app)
- Amended by: ADR-089 (decision 4: sign out is in My profile, not on every page)

## Decision

1. **Applications (web and app)** shows one card per application: date, countries, one status. Pressing it opens the application's
   own page with the approvals per country, payment, questions, documents, authorisation and renewal.
2. **The card names what waits for the traveller** (a payment, a question to answer), so nothing is missed by closing the details.
3. **After sending or paying** the application that was sent or paid opens.
4. **Sign out (app)** is an icon in the title bar of every signed-in page and asks before it signs out. It is added by the shell, so a
   new page has it without work. The button in Settings stays and asks too.
5. **Android's calendar and clock (app)** use the app's colours, light and dark. The app had no Android colours of its own, so the
   dialog's Cancel and OK were grey and looked switched off. The first version put colours into MAUI's theme and showed white days on
   a white calendar on Ahmad's phone (29 December 2026, 11:06 UTC): that dialog background is fixed white outside AppCompat, and MAUI
   keeps one dialog that mixes the phone's theme with the app's. Now every opening makes a new dialog on Android's own light or dark
   theme, by what the app shows. The emulator walk measures the contrast of a day, Cancel and OK in both (at least 4.5 to 1).

## Alternatives considered

- **Open and close the details inside the list**: what was there and what Ahmad asked to change.
- **Sign out in the bottom menu**: Android shows five entries at most, and all are used.
