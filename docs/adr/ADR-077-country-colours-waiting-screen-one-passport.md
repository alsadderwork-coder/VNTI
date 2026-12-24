# ADR-077: Country colours from the flag, one passport, a waiting screen, and named identity failures

- Status: Accepted for implementation (Ahmad, 24 December 2026: "add branding for each country based on the flag colors",
  "in the application i cannot delete/edit the passport this should be only one passport", "we should add z index loader",
  "keep my correct data as seeded data in the simulation", then "start implementing")
- Date: 24 December 2026
- Amends: ADR-039 (branding preferences), ADR-050 (Jordan's simulated civil register)
- Keeps: ADR-046 and ADR-048 (VNTI layout and mark), SRS FR-APP-053 (a passport belongs to one profile)

## Context

Travellers saw "Document Authenticity" as the only reason for a failed identity check, and that the expiry date might be
wrong, which the check does not compare. The cause is the register: the simulated issuing country did not know the
passport number, or knew it with other names or another date of birth. Four more findings came with it: old error labels
stayed on the page, a second press was possible while a request ran, a passport could not be corrected or removed, and
every country looked the same.

## Decision

1. **An identity check says which check failed and what to do.** The provider returns a reason code beside the outcome:
   `not-on-register`, `details-differ`, `expired-on-register`, `document-rejected`. It is stored with the evidence. The
   traveller sees a sentence per failed check. It never says which field differs, because that would let someone find a
   stranger's details by trying. The simulator's register page, a test tool, does show the field, for the last 20 checks.
2. **Spelling differences that a passport itself has do not fail the check.** Letter case, spaces, hyphens and apostrophes
   in names and spaces and hyphens in the number are ignored. A missing given name still fails.
3. **One passport per profile.** Until the identity check passes, the traveller edits or removes it. After that a change
   is a new passport and needs a new check. A passport that never passed a check is `Cancelled` when it is replaced or
   removed, so a mistyped number does not block its real holder. One that passed is `Superseded` and stays with the
   profile. The application shows the current passport only; the profile page shows earlier ones as read-only history.
4. **Colours come from the flag.** `@vnti/ui` holds primary, accent and menu colour and the stripes of the 19 countries
   (values taken from the flag-icons 7.9 drawings, not from flag laws). They colour buttons, links, the active menu item, the end of
   the page header and a thin ribbon. The VNTI mark and layout stay, and red, amber and green keep their meaning: where the
   flag's main colour is red, another flag colour is the primary.
5. **Contrast is computed, not trusted.** Every colour is darkened or lightened until it reads (4.5 to 1 for text, 3 to 1
   for graphics) in light and dark. This also holds for colours an administrator types.
6. **Country settings overrule the flag.** An empty colour means the flag's. The active colours are published by the node
   with its catalogue and reach the traveller portal through the home service. A service page of another country wears that
   country's colours.
7. **One waiting screen.** A modal `<dialog>` in the browser's top layer, around the VNTI mark. It blocks at once, shows
   after 150 ms, stays at least 600 ms once shown, and appears on a page change only after 350 ms. Keys and presses do not
   reach the page or an open dialog below it. It stands still for people who ask for reduced motion.
8. **An error goes when its cause goes.** A field's message disappears when the field is corrected; an answer from the
   server disappears when the form is changed.
9. **A person's own register entry can survive a reset.** The simulators read `Platform/Cloud/local/civil-register.json`
   at start. Git and the Docker build ignore the file; the repository holds a synthetic example. The register page exports
   the people added by hand in that format. The hosted demo does not read it.

## Consequences

- The seed file holds real personal data in plain text on the owner's computer. It must not be shared or committed.
- `reason_code` is a new optional field of the business contract. A provider that does not send it gives the general sentence.
- The colours are a design reading of each flag. A government may ask for its official values; Country settings take them.
- Migrations: Vault 0036 (evidence reason), Home 0022 (country colours).
