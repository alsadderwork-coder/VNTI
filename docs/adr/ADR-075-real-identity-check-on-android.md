# ADR-075: Real identity check in the Android app

- Status: Accepted for implementation (Ahmad, 22 December 2026 14:44 UTC: "prepare the android to use real kyc so if it
  need sdk put it no simulation for this one on android"). The provider named here is a recommendation he has not
  confirmed (A403).
- Date: 22 December 2026
- Amends: ADR-027 decision 10 and assumption A39 (DG2 stays on the phone), for this case only
- Amended by: [ADR-076](ADR-076-face-photos-for-officers.md) (23 December 2026): the photos of a passed check are kept at home and
  sent to the destinations the traveller applies to; decision 4's "never stored" no longer holds for them
- Keeps: ADR-031 (identity is checked in the traveller's home country), ADR-044 (Business host per country), ADR-063
  (the server decides whether a chip is genuine), CLAUDE.md section 4 (no biometric template to a destination)

## Context

The app already read real passport chips, but its selfie was simulated: the app offered a list of outcomes and sent a
text token. The web portal uses the simulator's hosted page (SRS 6.28).

## Decision

1. **The app has no simulated identity check.** The outcome list and the simulated capture are removed. A home service
   without a real provider answers `kyc-not-configured` and the app says so. iOS says it is not supported yet.
2. **Provider: Regula Face SDK**, behind the existing `IIdentityVerificationProvider` port and a new `IIdentityCapture`
   in the app, so another provider replaces one class on each side. Comparison below.
3. **Flow.** The app asks its home service to open a capture and gets the Face API address and a tag bound to the
   account (keyed MAC, 15 minutes; 36 characters since 25 December 2026, see below). The SDK runs active liveness against the country's Face API. The app sends the
   capture reference with EF.SOD, DG1 and DG2. The home service runs Passive Authentication and the clone check first.
   Then the country's Business host asks the Face API, not the phone, for the liveness result, checks the tag, compares
   the live face with the chip portrait and deletes the session.
4. **The chip portrait is the reference, and only after the chip is proven.** A real capture requires the chip. If the
   chip is not verified, liveness and face match are recorded as not checked. DG2 goes only to the traveller's own home
   service and its Business host, is compared, and is never stored, logged or sent to a destination. For a trip
   re-check the app keeps DG2 in the phone's secure storage and the home service accepts it only if its hash is in the
   issuer-signed SOD it already holds.
5. **A real capture never reaches a simulator, and a simulated token is refused** where a real provider is configured,
   unless `Home:IdentityCapture:AcceptSimulatedCaptures` is set (local and demo stacks, whose web portal still uses the
   simulator). A capture is used once.
6. **A server fault says nothing about the traveller.** No licence, wrong configuration or an unreachable server makes
   the check unavailable. An unfinished check is inconclusive. Only a decided failure is recorded as failed.
7. **Nothing is claimed that was not checked.** Injection attack detection is recorded as not checked. Assurance levels
   are declared by the country in configuration from a report it has read; there is no default.

## Provider comparison (checked 22 December 2026)

| | Android SDK for .NET 10 MAUI | Where faces are processed | Needed to start |
|---|---|---|---|
| Regula Face SDK | Official NuGet bindings by Regula ([package](https://www.nuget.org/packages/Xamarin.Regula.FaceApi.Android)); the Basic core needs no licence file in the app ([docs](https://docs.regulaforensics.com/develop/face-sdk/mobile/getting-started/initialization)) | On a server the country hosts (Docker) | Server licence; a 30-day trial exists ([licensing](https://docs.regulaforensics.com/develop/face-sdk/overview/licensing/)) |
| iProov | Official MAUI package ([repository](https://github.com/iProov/dotnet-maui)) | iProov's service | Partner account and API credentials |
| Sumsub | Native Android SDK; no .NET MAUI plugin found ([docs](https://docs.sumsub.com/docs/get-started-android)) | Sumsub's service | Account and API token; our own binding |
| Azure AI Face liveness | No MAUI client SDK found ([Microsoft Q&A](https://learn.microsoft.com/en-gb/answers/questions/1839655/will-azure-face-liveness-detection-be-available-on)) | Azure region | Azure resource; our own binding |

Regula is recommended because it is the only one found with both an official .NET Android package and a server that runs
inside each country, which VNTI's sovereignty rule needs. AWS Rekognition and Innovatrics were not assessed in depth.
Regula states iBeta level 1 and 2 presentation attack testing
([product page](https://regulaforensics.com/products/face-recognition-sdk/)); the report was not read, and no claim of
CEN/TS 18099 injection testing was found. Prices were not researched.

## Correction, 25 December 2026: the length of the tag

Regula's API description allows a tag of 127 characters. The database of Face API 8.5.866 keeps the session in a column of
36, and the first test on a phone failed there: the server answered 500 to a tag of 106 characters. The tag is now 36
characters: base64url over the expiry (5 bytes), a nonce (6) and the first 16 bytes of the MAC. The stand-in in the tests
refuses a longer one.

## Correction, 25 December 2026: the first real passport

- EF.SOD on a chip is the CMS SignedData inside tag 0x77 (Doc 9303 Part 10). The home service read only the bare SignedData,
  as the synthetic chips delivered it, and refused a genuine chip. It now takes both; the synthetic chips have the tag too.
- Passport issuers may write the parameters of the elliptic curve out in their certificates. OpenSSL refuses such a key in a
  certificate chain. For these certificates the home service checks the one link of a passport's chain itself: issuer name,
  signature with the approved CSCA's own key, CA and key usage, validity, unknown critical extensions, then the CRL as before.
- The local Face API stops a worker after 120 seconds instead of 30: a selfie took up to 29 seconds on a laptop.
- `Home:IdentityCapture:CompareUnverifiedChips` (Ahmad, 25 December 2026: "just get the picture and make the kyc compare the
  pictures without verification for now, on production we will get that one") compares the selfie with the photo of a chip
  that could not be verified. dev-setup switches it on for a local stack, also an existing one. It is off by default
  and in the hosted demo, and a host outside Development refuses to start with it. The chip keeps its real state in the profile, in the evidence and for the
  destinations, whose rules then send the case to an officer.

## Verified and not verified

- Verified: unit and integration tests against a stand-in Face API (genuine, spoof, other person, foreign capture,
  replay, expired, forged portrait, unproven chip). The vendor's own server image 8.5.866 was started with the local
  stack's configuration, without a licence: session start, read, unfinished session, deletion, unknown session and the
  "no face found" match answer have the shape the adapter expects.
- Not verified: a licensed liveness decision and a real similarity score; the app on a real phone; a real passport.

## Consequences

- Passports without a chip cannot be verified in the app. That needs a document reader product with its own licence.
- The issuing country's CSCA must be in the home service's trust store, or the chip and so the face are not verified.
- The Face API does not authenticate callers. Only `POST /api/v2/liveness/start`, `POST /api/v2/liveness` and
  `POST /api/v2/liveness/video` may be published to phones; reading, deleting and matching stay on the internal network.
- Regula reports no image quality score and its similarity is on its own scale. A policy that asks for face match
  confidence 0.9 or quality 0.5 sends genuine travellers to an officer until the country sets thresholds from its own
  test (A405).
