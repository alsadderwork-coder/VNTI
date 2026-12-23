# ADR-076: Officers of the home and destination countries see the traveller's photos

- Status: Accepted for implementation (Ahmad, 23 December 2026: "the person image from the profile and the one taken from
  the KYC should be shown in all profile / trip preclearance", then "All of them home and destination in application and
  trip pre clearance")
- Date: 23 December 2026
- Amends: ADR-030 decision 3 ("no templates or images"), ADR-075 decision 4 (the chip portrait was never stored or sent)
- Keeps: ADR-031 (no shared gallery, the check runs in the home country), CLAUDE.md section 4 (no biometric template to a
  destination)

## Context

An officer decided on a person without seeing them. The identity check compared the passport photo with a live selfie and
kept only the outcome. Both pictures were discarded.

## Decision

1. **Two photos per profile, one per trip.** When liveness and face match both pass, the home service keeps the passport
   photo and the live photo of that check, in place of the previous ones. A trip clearance adds its own selfie. A failed
   check leaves no photo.
2. **They are photos, not templates.** No face vector is stored, sent or used for a search. Fingerprints and iris data
   stay where they were. No country gets a gallery it can search by face.
3. **They travel with the application or the trip** they belong to, in the same encrypted and signed message as the rest,
   under reserved codes (`face:passport`, `face:live`, `face:trip:<id>`) that no country can define as a document type.
   The destination checks code, format, size (1 MiB) and hash. A photo that fails is dropped and the application
   continues; the officer sees that there is none.
4. **Who sees them.** Officers on the case page and on Trip clearances in the destination, the same pages in the home
   country, and the home country's profile reviewers (possible duplicates, identity continuity). The traveller sees their
   own on the profile page. Opening one is audited.
5. **Storage.** The existing encrypted document store (ADR-058). Photos follow the profile's erasure at home and the
   case's retention and redaction at the destination. A trip selfie is deleted at home after 90 days.
6. **Consent says so.** The notice is a new version (`submission-2026-12-23`) and names both photos, the trip photo and
   who receives them, and says what is not sent. An application sent under an earlier notice gets no photos afterwards.
7. **Source.** Regula's match answer returns aligned crops of both images; those are used. The simulator draws synthetic
   portraits, so no real person's picture is in the repository or the demo.

## Consequences

- A destination now holds face images. Each country's legal basis and data exchange agreement must cover them. A photo is
  personal data; whether it also counts as biometric data depends on each country's law. This needs each government's
  legal confirmation (O53).
- Profiles verified before this change have no photos until the traveller's next identity check.
- JPEG 2000, which many passport chips use for the photo, is not shown by browsers. With Regula the crop replaces it.
  Another provider must return JPEG or PNG.
- Not verified: the crops of a licensed Regula server. The adapter follows the documented answer and leaves the photo out
  when the crop is missing.

## Alternatives considered

- Photos on request, with a reason: fewer copies, but an officer would ask on every case.
- The home country serves the photo live to the destination: no copy abroad, but the officer depends on the other
  country's system being up, and the home country would see each time an officer opens a case.
