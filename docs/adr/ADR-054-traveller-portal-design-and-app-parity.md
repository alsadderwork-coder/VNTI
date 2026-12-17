# ADR-054: Traveller portal design of its own, and the app's nationality-first and one-application screens

Status: Accepted for implementation (Ahmad, 17 December 2026, 14:28 and 14:29 UTC)
Date: 17 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-029, ADR-046 and ADR-048 for the traveller portal only (the government portal keeps them); closes the app part of O27

## Context

Ahmad (14:28 UTC):

> "i have seen in the traveller portal the ddl is white and the color is white can you please go through the website design and make sure its aligned and could be nominated for awwwwards"

> "did you apply the new traveller portal to the mobile app"

Ahmad (14:29 UTC):

> "However let's build it with the latest modern design"

Findings before this ADR:

- The nationality list on the home page sits in a navy panel. The panel sets white text and a transparent field. A native select draws its open list from the option's colours, so Chrome and Edge on Windows showed white text on a white list.
- The traveller portal used the government portal's frame: a sidebar of seven pages, breadcrumbs and a page finder, built for staff.
- The app still asked for a "home country" on sign-in (the rule before ADR-051). It had no screen for the one application, adding countries or renewing all at once.

## Decision

1. **Dropdown fix, both portals.** Options and option groups of every native select always take the popover colours (`theme.css`). The panel does not redefine them, so the list is readable in light and dark mode.
2. **A design layer of the traveller portal's own** (`Vnti.Web.Traveller/src/routes/layout.css`). The shared theme stays the government portal's. The traveller layer adds:
   - a softer canvas and fully rounded buttons (new token `--btn-radius`; its default keeps the government portal unchanged);
   - an "aurora" ground (slowly moving light and a fine grid) on every navy panel;
   - glass bars, large fluid headings, and sections that fade in on scroll where the browser supports scroll-driven animation.

   All of it is CSS. No new script runs and the CSP is unchanged. Reduced motion turns the movement off.
3. **Traveller frame.** Signed in: a glass top bar with the pages as pills from 1024 px. Below that width, a tab bar at the bottom holds Applications, Apply, Trips, Card and Profile; Member countries and Your data are in the account menu. Signed out: a floating glass header; the sign-in, sign-up and nationality pages use a split screen with the aurora panel and the form.
4. **Pass card.** VNTI's card is drawn as an object: ID-1 proportions, a chip, a holographic sheen and one tag per country. It is used as the home page picture (sample values, labelled "Sample card") and as the front of the issued card on the Card page. The card has no programme logo or third-party artwork (ADR-035).
5. **Home page.** Aurora hero with the nationality step, one card per member country (the one pre-clearance service with its price and validity, ADR-053), the four steps, and the traveller's data rights.
6. **Applications page.** The open application is shown as a journey: the first approval, then each country, each with its state in words and in colour.
7. **Arabic type.** IBM Plex Sans Arabic (SIL OFL 1.1, bundled through Fontsource), loaded only for Arabic characters through `unicode-range`.
8. **App parity** (closes the app part of O27):
   - sign-in starts with *Choose your nationality* (members and *Another country*). *Another country* asks for the member country the traveller applies to, among those whose published profile takes citizens of other countries;
   - Applications shows the open application with its country lines, *Add countries* and *Renew all*;
   - Apply adds countries to the open application instead of starting a second one, and leaves out countries already in it.

## Consequences

- The government portal looks the same, apart from the dropdown fix and the Arabic font.
- The design was checked with screenshots against a fresh local stack: home, sign-in, Applications, Apply and Card, in light and dark mode, English and Arabic, at 1440 px and 390 px. A design award is judged by others: this ADR does not claim one.
- The app's Android build is compiled only in CI (the Android SDK cannot be downloaded in the development container); the shared net10.0 target builds locally.

Details are assumptions A219 to A223 in docs/handover/assumptions-and-open-items.md.
