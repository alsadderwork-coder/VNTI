# ADR-063: Changes agreed in the page walkthrough (traveller side)

Status: Accepted for implementation (Ahmad, 18 December 2026, 07:15 to 11:12 UTC, thread "Explain VNTI pages and business flow"; "start implementing", 11:12 UTC). Details marked as assumptions are A264 to A279 and can be overturned.
Date: 18 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-013 (financial documents), ADR-027 (chip data the app sends; chip and Active Authentication were not run), ADR-041 (trips), ADR-049 (decision reasons), ADR-051 (application flow)

## Context

Ahmad went through the traveller pages one by one and said explicitly which changes go on the plan. The plan (project file `plans/walkthrough-planned-changes.md`) holds 18 items; item 10 (the traveller web portal becomes an information site once the Android app is tested) is the last step and is not part of this change. The agreed behaviour is written for testers in `docs/requirements/VNTI-BRD-001-agreed-behaviour.md`.

## Decision

Registration and profile

1. Item 2: the nationality is chosen before the account exists. A citizen of another member country is sent to their own country's portal at sign-up, not refused later.
2. Item 15: the profile form uses a calendar date picker, searchable country lists (member countries or the whole world, as the field needs), an ISCO-08 major group list for the employer role, and a phone field with a country code checked per country. The visit radio boxes, the transliteration scheme, the bank connection and the employer registration number are removed. The date of birth is not in the future and not before 1900; the passport expiry is after today.
3. Item 15 and item 8: new country settings, published with the country profile: minimum age (default 18), minimum remaining passport validity in months (default 6), "chip passport required" (default off), the Get clearance window in hours (default 24) and whether officers may write free text to travellers. The home service checks age, passport validity and the chip rule before payment.
4. Item 16: a member's citizen never sees or sends their own country as a destination; the home country approves first (ADR-049).
5. Item 17: documents are collected only in the profile. The profile lists the union of document types any member asks for, tagged with the countries that ask; a type is required only for the countries the traveller chooses. Apply, add-country and renew ask for no documents and link back to the profile when one is missing.
6. Item 18: a new application goes through one guided flow: details and passport, countries, what those countries ask for, identity check, review and submit. Until the first application is submitted the portal shows only the flow, sign out, language, help, member-country information and "Your data".
7. Item 1: forgot password for travellers (home service) and staff (node): an 8-character single-use code by e-mail, valid 30 minutes, void after five wrong attempts; the answer is the same whether or not the address has an account; every refresh token of the account is revoked on reset.

Passport chip and printed MRZ

8. Item 6: the home service reads name, date of birth and nationality from DG1 (TD3 or TD1) and compares them with the typed details under the Doc 9303 Part 3 rules (Germany's D as DEU, either transliteration of a diacritic, apostrophes dropped, truncated name fields). A mismatch is a failed `DocumentDataMatch` evidence and the profile goes back for correction.
9. Item 7: the home service is the terminal for Active Authentication and Chip Authentication (Doc 9303 Part 11, section 6). The app reads DG14 and DG15 with the other files and asks `POST /api/traveller/profile/chip/challenge`; the home service answers with an 8-byte challenge and, for Chip Authentication, an ephemeral key on the chip's curve and one command protected with the session keys it derived. The phone relays INTERNAL AUTHENTICATE, the MSE and GENERAL AUTHENTICATE commands and the protected command in the same NFC session and returns the answers. The session secret is kept only inside a token sealed with the home service's field key (5 minutes, bound to the account). The check counts only after Passive Authentication covered DG14 and DG15; a failed answer sets the chip to Failed. Evidence kind `ChipAuthenticity`; the officer sees "clone check passed / failed / not run". Destinations rely on the home service's record: they cannot repeat the check without the passport.
10. Item 9: for a passport without a chip, or a phone without NFC, the Android app reads the printed MRZ with ML Kit on the device, from the camera or from a picture in the gallery; the picture is not uploaded. The home service checks the check digits again and compares the MRZ with the passport record and the typed details, recorded as `DocumentDataMatch` with assurance level 1 and the method "printed MRZ ... low assurance". The officer sees "printed MRZ only". The provider's document authenticity check stays the proof that the document is genuine. iOS (Apple Vision) waits for O16.
11. `Vnti.Mrtd` (no dependencies) is shared by the app (reader) and `Vnti.Infra` (terminal), so one implementation of the Doc 9303 protocols serves both ends.

Destination side

12. Item 5: each destination checks only its own earlier decisions on the person. Intake stores a keyed identity lookup (name, date of birth, nationality) next to the document lookup; the officer sees this country's earlier applications and decisions; conditions and risk criteria read `history.previouslyRefused`, `history.previouslyGranted`, `history.previousRefusals`, `history.previouslyRevoked`. No other country is asked (ADR-031).
13. Item 11: watchlist screening runs on the passport name and on every other name the destination received (native script, alias, previous); each hit records which name matched and the officer sees it.
14. Item 13: officers choose a decision reason from the country's list (settings, labels per language, grant or refuse) instead of typing a code. The internal note stays at the destination. An optional note to the traveller is allowed only when the country's setting allows free text (at most 1,000 characters). The hosting country stores the reason code and the note encrypted; the note is shown only to the traveller.
15. Item 14: two levels. The pre-clearance (once, 365 days, multiple entry) asks no trip questions: the seed packs drop purpose, arrival date, length of stay and funds, and the rules on them. "Get clearance" opens within each destination's window before departure: a new selfie checked at home, then the trip form (purpose from the country's list, dates, flight, stay), then the destination's trip workflow. The workflow switch `tripAutoClear` decides whether a clean trip is cleared automatically or held for an officer. No answer before departure means normal border processing, never a refusal; a refused trip does not revoke the pre-clearance.

Documents

16. Item 12, reversing ADR-013 for files and CLAUDE.md section 4 for financial documents: the hosting country sends the analysed financial documents (bank statement, salary certificate, payslip, tax document, sponsorship letter) as files to a destination whose service takes financial evidence, with the extracted figures and issues as before. A document goes to a destination only if the destination asks for it (financial evidence counts as asking for financial files), the hosting country has not withheld that type for that destination, and the traveller consented. The hosting country's rule is an exception list ("do not send type X to country Y", dual control). A withheld type never blocks submission: the traveller is warned before payment and the officer sees "withheld by the hosting country".

Deployment

17. Item 4: in production the government portal is published only on the country's internal network. The Helm chart puts every service in `internalIngress.services` (default `webGovernment`) on a separate ingress class or Gateway and labels each route `vnti.dev/exposure`. Local clusters and the hosted demo keep it public (synthetic data only).
18. Item 3: the agreed-behaviour BRD is kept in the repository at `docs/requirements/VNTI-BRD-001-agreed-behaviour.md`; the project-file copy stays the master.

## Consequences

- SRS v3.5 section 6.18 (FR-WLK-001 to FR-WLK-017, AT-067 to AT-074).
- Migrations: Home 0015 to 0017, Node 0039 to 0043, Vault 0029 to 0033.
- A destination now receives financial files, so its retention and access rules for case attachments apply to them; a hosting country that may not send them for a destination must add the exception before go-live.
- The clone check needs the phone to stay online during the NFC read (one request between the read and the challenge). Chips without DG14 or DG15 are not affected; Passive Authentication remains as before.
- The printed MRZ proves only that the traveller typed what is printed; it is not evidence that the document is genuine.
- The local stack needs `docker compose down -v`, the secrets folder deleted and a fresh start, because seed packs and settings changed.

## Alternatives considered

- Verifying Active Authentication on the phone and sending a verdict: rejected, the phone is not trusted (Ahmad 08:35 UTC).
- Sending only extracted figures, never financial files (ADR-013): replaced by Ahmad's 09:59 UTC decision.
- Asking documents on the apply page: rejected; documents live in the profile (item 17).
