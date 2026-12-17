# ADR-046: Portal and console design aligned with AMAN, and small screens

Status: Accepted for implementation (Ahmad, 16 December 2026: "When I run VNTI, the web application does not match the AMAN design, and it is not fully mobile responsive. Please take care of both."; proposal approved with "Yes, build it")
Date: 16 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-038 (modern UI: gradients, large radii, lifted cards and the sidebar on tablets), ADR-029 (the operations console was left out of the design system)
Amended by: ADR-048 (navy panel for page headings and signed-out pages)

## Context

ADR-029 took AMAN's light theme as the base and ADR-038 added a deeper navy, gradients, softer shadows and larger radii. The result no longer looked like AMAN. The shared kit also had no table, filter card, user menu or form dialog, so every page had built its own, and the operations console kept its original unstyled look.

A measured audit of the running portals and console (53 pages, at 375, 768 and 1280 px, in English and Arabic, the console in English only, 291 checks) found the page scrolling sideways in 47 of 192 government checks, 4 of 72 traveller checks and 3 of 27 console checks. The causes were tables without their own scroll area, forms inside table rows, grids that grew to their widest child, and a full-width sidebar on tablets.

## Decision

1. **Flat look.** One blue for actions, a neutral grey canvas, white cards with a thin border and 14 px corners, small rectangular status labels. No gradients and no lift on hover; a shadow is used only for things that float (menus, dialogs, the drawer). Dark mode stays. The values live in `packages/ui/src/theme.css`.
2. **One of each in the shared kit.** Page header, table, filter card and filter links, pagination, card header, user menu and form dialog. A page composes them and does not restyle them.
3. **Row actions open a dialog.** A table row holds buttons; the fields, including the audited reason, are in the dialog. Form actions and field names are unchanged.
4. **Small screens.**
   - Below 768 px: the navigation is a drawer, fields and buttons take the full width and are at least 40 px high, and a table narrower than 28rem shows each row as a card with the column name beside each value. This is a CSS container query, so it needs no script and also applies to a narrow table on a wide page.
   - 768 to 1023 px: the sidebar is an icon strip that opens over the page.
   - While the drawer or the strip is open it holds the keyboard focus and the page behind it is inert; Escape closes it and returns to the menu button.
   - From 1024 px: the full sidebar, which the user can collapse; the choice is kept in a cookie.
   - The page itself never scrolls sideways. Only a wide table, the workflow canvas, a matrix and the filter links may, inside their own frame.
5. **Right to left.** Layout uses logical properties. A value in another script (a name, a document number) is isolated with `bdi` inside its block, so it keeps its own direction without moving to the other side of the row. The shared translator does the same for values inside a sentence, and the shared date formatter for Arabic dates, which would otherwise be scrambled inside left-to-right text such as the card.
6. **The operations console uses the same tokens.** It is server-rendered .NET without a front-end build, so it has its own hand-written `wwwroot/app.css` with the same values, the same bundled font and the same sidebar, cards and tables. Its drawer and dialogs use the browser's popover API, so it still needs no script. It stays in English.

## Boundaries

- AMAN is a visual reference only (ADR-000). Its web front end was read, nothing was changed in it, and no code, logo, name, artwork or border-control term was taken from it.
- No new package. The icon outlines in the console come from Lucide (ISC), and the font is DM Sans (SIL Open Font License); the portals already use both.

## Consequences

- A colour changes in two files: `theme.css` and the console's `app.css`.
- Dialogs, menus and tooltips render inside an `#overlays` element that each portal layout must provide, so that they follow a country's branding and the reading direction.
- Building or changing a large workflow stays a desktop task. On a phone the designer stacks and can be read and lightly edited.
- The applications list still filters by status only. Searching it by number, name or officer needs an API change.
- The traveller's card keeps its own design (ADR-035). The mobile app is not part of this decision.

## Alternatives considered

- Page-by-page overrides: faster for one page, but the same faults would return with the next one.
- Horizontal scrolling for every table on phones: less work, but the actions and the status end up off screen.
- A shared stylesheet built by the portals and copied into the console: one source of colours, but it ties the .NET build to the front-end build for about 200 lines of CSS.
