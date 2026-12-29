# ADR-089: Passport chip as pictures, one line per country, refusal reasons per country, cases always kept

- Status: Accepted (Ahmad, 29 December 2026, 11:25 to 12:14 UTC; start 12:15 UTC). Details marked "assumption" are A467 to A471
- Date: 29 December 2026
- Amends: ADR-063 item 13 (decision reasons), ADR-083 (page picture), ADR-085 decision 3 (legal hold), ADR-088 decision 4 (sign out)

## Context

Ahmad tested the app and the officer portal with a real passport on a real phone and gave a third list of findings (items 11 to 20).

## Decision

1. **"Does your passport have a chip?" is answered with pictures** (web and app): two cards, a passport cover with and without the chip
   symbol, and "I'm not sure", which takes the chip way first. The symbol is drawn in code; no real passport cover is shown.
2. **The picture of the passport page is offered only after a failed chip read of this passport**, as the alternative. The app broke
   this in two cases: it remembered a failure across applications and accounts until it was closed, and a new application opened on
   the picture when the last passport had been sent by picture. Both are gone; a new application starts with the chip again.
3. **The camera button of the chip step** fills in number, birth date and expiry. It is now called "Scan to fill in the details" and
   says that the picture stays on the phone and is not sent. That picture is dropped after the reading.
4. **Where to hold the phone** is one text: the place the phone reports, or else the general advice, never both.
5. **Sign out (app)** is at the end of My profile and asks first. The icon in every title bar (ADR-088) is removed. Settings offers it
   only before the first application, when there is no profile page yet.
6. **The page of one application** (web and app) shows the status of the whole application once, then each country once, the home or
   primary country first, as a closed line with its status. A line opens by itself only when that country waits for the traveller
   (payment, question, identity check).
7. **"Add to wallet" is one step**: pressing it sends the one-time code by e-mail and opens the wallet. "Send the code again" stays for
   a mail that did not arrive. The code itself stays: the offer can be photographed, and the code binds it to the traveller's mailbox.
8. **The reason of a decision**: never given for an approval. For a refusal each country decides in its settings ("Show the reason of a
   refusal"). When it is off, the country does not send the reason to the hosting country at all, so no screen, export or
   interface can show it. The country's own case keeps it. The free note to the traveller has its own setting, as before.
9. **Cases and travel records are always kept.** No period is set by default, nothing is removed, and the "Legal hold" button is gone
   from the officer portal because there is nothing to hold back. A deployment can still set a period
   (`Retention:CaseContentDays`, `Retention:MovementDays`); the removal and the hold behind it stay in the service, tested, unused. A
   period per country in the portal is built when a country asks (Ahmad: "always keep, if they want we will build it by then").
   A traveller's own request to delete the profile is not changed.
10. **The officer's actions on a case** (Claim, Take action, Release, Reassign) stand in one bar at the bottom of the page, always in
    view. "Take action" still opens the dialog. Buttons that act on one row stay on that row.

## Consequences and limits

- A traveller who is refused by a country with the setting off reads "refused" and, if the country allows it, the officer's note.
  Whether a country's law obliges it to give reasons, and to name a remedy, is that country's question (O68, not verified here).
- Keeping personal data without a period can conflict with data protection law that limits storage. Not verified per country; it
  must be settled with each government before real data is used (O68). The switch exists, so no change of the code is needed.
- No migration. The settings of a country without the new switch read as "shown".

## Alternatives considered

- **Hide the reason only on the screen**: rejected; the hosting country would still hold it and the data export would show it.
- **Remove the retention code**: rejected; a country may ask, FR-AUD-004 is a P0 requirement, and the code is tested.
- **Drop the wallet code**: rejected; whoever photographs the offer could then take the credential.
