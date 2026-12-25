# ADR-081: The app's first screen shows the operator's content; after the nationality everything is the country's

- Status: Accepted for implementation (Ahmad, 25 December 2026, 08:28 UTC: "the landing page even in the phone will take the data
  from the operator module, once the user select the nationality, user will be navigating the selected country branding and
  pages")
- Date: 25 December 2026
- Amends: ADR-080, ADR-073 (the content also fills the app), ADR-077 (the title travels with the colours)

## Context

The portal's home page is filled by the operator (ADR-073). The app showed that content only on a separate page. The title a
country sets under Country settings never reached a traveller: settings live at the country's node, and only the colours were
passed to its home service. So the traveller portal always said "VNTI", although its header was built to show the title.

## Decision

1. **First screen of the app** = the operator's notices, title, text, steps, questions, and the data rights, around the
   nationality. The nationality stays near the top. The last published content is kept on the phone, so the next start shows
   it at once and it is there offline. Before anything is published the built-in words show.
2. **The country's title** (English and Arabic) is part of the country profile message, next to its colours. The home service
   serves it, so the traveller portal shows it too. A language left empty shows "VNTI".
3. **From the nationality on**, every page of the app has a header with the title and the name of that country, in its
   colours, and public pages opened from the first screen come from that country's service.
4. The slogan, logo and sign-in backdrop of Country settings stay on the officer portal: the traveller portal does not use
   them, and the app follows the traveller portal.
5. **The flag line** of the first screen lies below the phone's own bar. It was behind it and could not be seen.

## Consequences

- One title for both portals of a country: a title written for officers is now also read by travellers.
- Home migration 0023 adds the two columns. A country's title arrives with its next profile message; the node sends one at
  each start and when settings are activated.
