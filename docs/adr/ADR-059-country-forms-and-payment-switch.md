# ADR-059: Country forms per nationality, a payment switch per service, and a common form experience

Status: Accepted for implementation (Ahmad, 18 December 2026, 05:17 and 05:30 UTC)
Date: 18 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-038 (workflow pages), ADR-040 (service content and fees), ADR-051 (adding a country to the application), ADR-053 (one service per country)

## Context

Ahmad (05:17 UTC): "you can check aman form , in the system context , in the workflow pages , now what we will do , each country can set a form for certin nationalities , and can also set a payment every time , when the user wanted to add country to the application , if the form is designed it will as the user to fill the details , if they reqiure payment , also it will as the user to pay other than this it will submit directly to the country".

Ahmad (05:30 UTC), same PR: required fields marked with a red star; modern dropdowns, check boxes and other controls; no browser (HTML5) validation bubbles, the message shown under the field; toasts at the top right; after add or edit, go back to the list page.

AMAN, read on his device on 18 December 2026 (read only, nothing copied): its form designer stores a form as code, name, description and a layout JSON. A layout is rows; a row has 1 to 4 columns; a column holds controls and may hold rows again, two levels deep. Control kinds: heading, text box, text area, toggle, date picker, lookup list. VNTI follows the same model and limits; the code is VNTI's own.

## Decision

1. **Forms library per country.** The node keeps `country_form` (Node 0037): code (`^[A-Z][A-Z0-9-]{1,39}$`, unique), name per language, description, layout JSON, who changed it and when, optimistic version. Gov portal page `/forms` (list) and `/forms/<code>` (builder: palette, drag or click to add, 1 to 4 columns, nested rows to depth 2, field properties per language, preview with live checks). Endpoints on Vnti.Api.Workflow: `GET/PUT forms`, `GET forms/{code}`, `POST forms/{code}/delete` (refused with 409 while a service draft names the form). Permission: `products.manage` (A246).
2. **A service names forms by nationality.** The service editor has a tab "Forms and payment". Each entry is a form code and a list of nationalities (alpha-3); an entry without nationalities is the default for everyone else. At most 10 entries, one default. The traveller of a listed nationality gets that form; otherwise the default form; otherwise no form.
3. **The published version carries a copy.** When a version is sent for publication the node copies each named form's name and layout into the definition, as blocks are copied (ADR-038). A published version never changes when the library changes; the design keeps only the codes (A248).
4. **Form fields are questions.** Each control except headings becomes a question of the service for that nationality, keyed by the control id, so the existing paths apply: required checks at home and at intake, sealed answers (ADR-037), the officer's case view. Extra checks: a required toggle must be "yes" (it is a confirmation, A247), dates are `yyyy-MM-dd`, text up to 200 characters, text areas up to 2000, a lookup answer must be one of the service's choice codes (A249). A control id may not reuse a question id.
5. **Payment switch.** `paymentRequired: false` on a destination service means the quote is zero with no lines: no checkout opens, no platform fee is added, and the country's request is submitted at once. Leaving it unset keeps today's behaviour (fees as configured). A service that takes no payment cannot have its fee due at a payment step; the switch does not apply to the home approval service.
6. **Officer view.** The case detail lists answers with their labels from the pinned version and the form code; a choice shows "label (code)".
7. **One form experience in both portals** (`@vnti/ui/form-ux`, installed in each root layout): a red star after the label of every required field; browser validation bubbles turned off (`novalidate`) and replaced by a message under the field, in English or Arabic, with `aria-invalid` and focus on the first invalid field; a form opts out with `data-native-validation`, a button with `formnovalidate`. Restyled check boxes, radios, date pickers and select (chevron everywhere; the open list is styled only in browsers that support `appearance: base-select`, A251).
8. **Toasts top right** (top left in Arabic).
9. **Back to the list after add or edit.** Detail pages for services, users, workflows and blocks go to their list page after a successful save or action and the list shows the toast (`?done=<message key>`, removed from the address afterwards) (A250).

## Consequences

- A country can ask different nationalities for different details, and can run a service without payment, without any code change.
- Forms are not versioned in the library (as in AMAN); the version that matters is the copy in each published service version.
- The mobile app does not render forms yet (O31): a traveller whose nationality has a form must use the web portal for that country until it does. The app still shows the fee or "no payment" from the catalogue.
- Tests: `ApplicantFormTests` (11 unit tests on layout rules, choice of form, quotes without payment) and an end-to-end test (library, refusal of a bad layout and of officers, a Syrian traveller with missing, unconfirmed and badly dated answers refused, then submitted without payment; the officer sees labelled answers; a Jordanian traveller needs no form; a library change after publication does not touch the published copy).
