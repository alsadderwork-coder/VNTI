# ADR-080: The app wears the country's colours and shows the Potential countries page

- Status: Accepted for implementation (Ahmad, 25 December 2026, 08:05 UTC: "make it in the app : the country colours and the
  Potential countries page"; 08:17 UTC: "go over all the things we agreed on the traveller web portal, and make sure its applied
  on the traveller mobile app")
- Date: 25 December 2026
- Amends: ADR-079 (closes O59)
- Keeps: ADR-077 (colours from the flag, chosen colours overrule), ADR-046 and ADR-048 (VNTI layout and mark)

## Context

ADR-079 made the app follow the portal, except for two things: the app was blue for every country, and the research page
"Potential member countries" existed only in the portal.

## Decision

1. **The same colours, computed the same way.** `CountryColours` in `Vnti.Wallet.Core` follows `branding.ts`: the colours the
   country chose in Country settings, else its flag's; darkened until white text reaches the contrast of WCAG AA. The flag
   colours are generated from the portal (`npm run app-texts` writes `web.colours.json`). A unit test compares the app's
   result with the portal's own for all 19 countries and five chosen sets, light and dark.
2. **Where they show**: the line in the flag's colours at the top of each page, buttons, links, the open tab and the page
   headers. The page of a service wears the colours of its destination, whatever the traveller's own country, as in the portal.
3. **When they change**: on the first screen as soon as a nationality is selected, and after sign-in for the country that
   holds the profile. The chosen colours of a country are remembered on the phone, so that the next start does not show the
   flag's colours first. They are not personal data. Without a country the app has VNTI's colours.
4. **The Potential countries page opens from the first screen**, without signing in, as in the portal. It uses the research set
   that the country published in its page texts when that set is complete, else the one shipped with the app, which is
   generated from the portal's (`web.research.json`).
5. **Laid out for a phone**: five section buttons with one section at a time, and cards in place of the wide tables. The data,
   texts, filters, order, sources and warnings are the portal's.
6. **The rest of the portal, compared page by page** (SRS 3.27 section 6.36). Added to the app: operator notices on the first
   screen, the authorisation number and signed credential, the card's type and country codes, the identity photos on the
   profile page, automatic payment of an entry right that opens late, fees with expedited processing, light and dark.
   Corrected in both: the text about financial documents still said that destinations receive only figures; since ADR-063
   they receive the files.
7. **What stays different on purpose**: no Print button for the card, because the app blocks copies of its screens (ADR-028);
   no list of test users and no test register link; the app reads the passport's chip and takes the selfie itself, where the
   portal opens the provider's page.

## Consequences

- A change of the built-in research or of a flag's colours reaches the app with its next release; a set published in the page
  texts, and chosen colours, reach it without one.
- The research itself is in English in both languages; the page says so in Arabic, as the portal does.
- The page remains research, not a list of commitments: the portal's warnings stay above every section.
- The phone's own bars and the app's icon keep VNTI's colours.
