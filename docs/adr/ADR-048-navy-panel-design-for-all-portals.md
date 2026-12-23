# ADR-048: Navy panel design for the public and inner pages of all portals

Status: Accepted for implementation (Ahmad, 16 December 2026: "Confirmed and apply it even for the inner pages for all the portals", after a picture of the proposed home, services and sign-in pages)
Date: 16 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-046 (page heading, signed-out pages and logo of the portals and the console)

## Context

ADR-046 aligned the portals with AMAN. The traveller's public pages stayed plain: a centred title, cards labelled with country codes, and "1 entries". Ahmad asked for a stronger design based on current award-level sites, saw a picture of it and confirmed it for the inner pages of every portal as well.

## Decision

1. **One navy panel.** `brand-panel` in `theme.css` is a navy ground (`--panel`) that redefines the colour tokens for what is inside it, so the existing buttons and badges fit without variants of their own. It is the same navy in every country; a country's own colour stays on buttons and links.
2. **Where it is used.** The page header of every inner page, the header of the workflow, block, run and service editors, the traveller home page, the country analysis and the signed-out forms. The console has the same panel in its `app.css`.
3. **Signed-out forms** (sign-in, registration, e-mail confirmation, invitation) share one frame: panel beside the form from 1024 px, above it on smaller screens.
4. **Map of the destinations.** `destination-map.svelte` draws the capitals at their real positions, as plain SVG without a map service. The traveller portal shows routes from the one profile to each published destination; an officer portal shows its own country. A destination without known coordinates is left off the map and stays in the lists. The map is not mirrored in Arabic.
5. **Countries by name.** Traveller pages show country names in the reader's language instead of codes, except the trip summary on the card page. Counts use the language's plural forms, including the Arabic dual.
6. **The VNTI mark** replaces the letter "V" tile.
7. **More line spacing.** Body text uses about 1.65 times its size instead of 1.43 to 1.5, small text 1.55, headings about 1.3, and headings are less tightly tracked (Ahmad, 16 December 2026: the lines were too close together to read easily). The values are theme variables in `theme.css` and the same numbers in the console's `app.css`.

The other rules of ADR-046 stay: flat surfaces, no lift on hover, shadows only on floating things, dialogs in `#overlays`, 40 px fields on phones, and no page that scrolls sideways. No new package.

## Consequences

- The home page and the signed-out traveller forms read the public catalogue. When it does not answer, they show without the countries.
- A new member country needs its capital's coordinates in `destination-map.svelte` to appear on the map.
- The wording "A country may check it again before your first visit" follows ADR-034. The Arabic text needs the same native review as the rest.
- Known and not changed here: the success and warning label colours in light mode and the white text on the dark mode's blue button are below the 4.5:1 contrast of WCAG AA. These values are older than this decision.

## Amendment, 23 December 2026: compact pages

Ahmad: "minimize the white space in all the pages, being modern does not need to have a lot of white space". Page headers,
cards, filters, table rows, gaps and line heights are tighter in the traveller, government and operator portals. The
officer's case page fills two columns independently, so a short card leaves no gap beside a long one. Font sizes and
control heights are unchanged, so touch targets stay as they were.

## Alternatives considered

- Only the public pages: smaller, but the portals would look like two products.
- Separate button and badge variants for the dark ground: more code in every page that uses the header.
- A map library: a new package and an outside service for at most seven fixed points.
