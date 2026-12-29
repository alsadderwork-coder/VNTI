# ADR-083: The passport is read in a step of its own; one name field; an unpaid application is a draft

- Status: Accepted for implementation (Ahmad, 29 December 2026, 06:19 to 06:33 UTC). Details he did not state are assumptions
  A453 to A460; open items O63 and O64
- Date: 29 December 2026
- Amends: ADR-051 decision 2 (one open application), ADR-063 (document types of the example services), ADR-075 (chip and
  selfie in one step), ADR-079 decision 5 (which passports go to an officer)

## Context

On a real phone the chip was read again for every identity check, and a middle name typed in another way than on the chip
stopped the traveller with a message that also named an unrelated certificate. A passport whose chip did not answer had no way
forward. An application that was sent but not paid blocked a new one.

## Decision

1. **The passport step.** The app reads the chip once, in the first step. `POST /api/traveller/profile/passport/chip` takes the
   passport number, issuing country, expiry date, name, date of birth and nationality from it. The clone check is judged
   there, while its challenge is valid. The read is kept encrypted in the home country's vault until the identity check has
   passed, at most 30 days, then removed. The selfie step only takes the selfie. The certificates are checked at both steps.
2. **What the traveller still enters before a read.** Passport number, date of birth and expiry date: the chip opens only with
   them (ICAO Doc 9303 part 11). The app scans them from the printed lines or takes them typed.
3. **One name field for the traveller**, "Name as written in passport". The officers and the interfaces between countries keep
   surname and given names apart. The chip or the printed lines decide where the name divides; without either, the last word
   is the surname until an officer or a read corrects it. A chip that had no room for the whole name accepts the full name
   when it begins as the chip does.
4. **The issuing country is not asked.** It is read from the chip or the printed lines, and is the traveller's own country
   where neither was read. It is still needed: for the certificates, the issuing country's register, the lost and stolen
   document check, and to find the passport at the border.
5. **A chip that cannot be read.** After one failed try, or at once on a phone without NFC, the app offers the picture of the
   photo page. The passport then goes to an officer of the home country as one without a chip does (ADR-079), marked "chip not
   read", which officers and destinations see apart from "no chip". The document carries `NotReadable`.
6. **The photo on the page.** Where the country has the face service, it cuts the face out of the picture
   ([Regula Face API, detect](https://docs.regulaforensics.com/develop/face-sdk/web-service/)). The traveller sees that photo
   before the selfie; a picture without a face is refused at once. No separate ICAO photo is asked for.
7. **Where to hold the phone.** Android 14 and later can report the size of the phone and the place of its NFC antenna
   ([`NfcAntennaInfo`](https://developer.android.com/reference/android/nfc/NfcAntennaInfo)). The app draws that place and lays
   it over the passport; a phone that does not report it gets the middle of the back. Android reports only that a chip is
   there or gone, never how far it is, so the app names another place every 10 seconds, and vibrates when the chip is found or
   lost.
8. **An unpaid application is a draft.** The traveller pays, changes or discards it; an application sent while a draft exists
   replaces it. There is still one application at a time. Officers do not see drafts in their queue; they find one by its
   number or with the status filter. A payment that arrives after the draft was discarded is refunded by the country that
   collected it.
9. **Document types.** The example services ask for "Airline loyalty card" (`loyalty-card`, optional) instead of "Proof of
   accommodation" (`accommodation`). Files already uploaded stay readable.
10. **What does not block is not a reason.** Evidence that a test stack records without holding it against the traveller is
    marked `informative`; the traveller does not see it under "did not pass".

## Consequences

- The web portal has the same fields, the photo of the page and the drafts. It cannot read a chip; its identity check stays
  the simulated provider's page. This is the one difference from the app, as in ADR-075.
- Someone with a manipulated chip can say that it cannot be read. The officer is told so on the case, and a country can
  require a chip (BR-PRF-13).
- A stack that is already running keeps the old document type: seed files are applied once. Reset the local stack, or change
  the document types of the service in the government portal.
- A payment confirmed at the same moment as the discard, followed by an automatic grant, is refunded, and the grant is not
  shown to the traveller.
- `NfcAntennaInfo` was not tried on the Galaxy S25 Ultra; whether that phone reports its antenna is open (O63).

## Alternatives considered

- **Rename the document type**: files uploaded as proof of accommodation would have become loyalty cards.
- **Several drafts**: two unpaid applications for the same countries, each with its own fee, against ADR-051.
- **Reading the chip again for each selfie**: proves that the passport is in the hand at that moment. The trip check does that
  before travel (ADR-063).
