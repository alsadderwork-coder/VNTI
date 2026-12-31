# ADR-096: Sign-in in the country's colours with clear answers, Remember me, unlock with the phone, and the pages of the app

- Status: Accepted (Ahmad, 30 December 2026, 10:57 to 12:30 UTC, "start" 14:11 UTC). Details marked "assumption" are A497 to A504
- Date: 30 December 2026
- Amends: FR-ID-002 (one general sign-in answer), BR-AUTH-03, ADR-079 (five tabs), ADR-028 (session in the app)

## Decision

1. **Sign-in and registration show the country's colours**, name and "Change country", web and app.
2. **A traveller is told why a sign-in failed**: the address is not registered in this country, the password is not correct, or the account is
   locked and until when. Registration already revealed a registered address. One internet address may try five unknown addresses a minute.
   "Forgot password" and staff sign-in keep the one general answer.
3. **"Remember me"**, off by default. On: 30 days since the last use. Off: 12 hours, and on the web the sign-in ends with the browser. Not for
   officers.
4. **Unlock with fingerprint, face or the phone's PIN**, app only, offered after the first sign-in. The renewal token is then stored encrypted
   with a key that the phone releases only after it confirmed the person. Asked at the start and after five minutes in the background. A
   changed fingerprint or face, or a removed screen lock, ends it: the password is asked. It opens this account on this phone; it is not
   an identity check. Android's own dialog is used, no package was added. Needs Android 11.
5. **The name as written in the passport is asked at registration**, required, and fills the profile, where it can be changed. The chip wins.
6. **"Show me how"** on the chip step, app only: four pictures, opens by itself the first time, offered after a failed read. A last position is
   tried: the open photo page.
7. **No Apply tab.** "Add a country" and "New application" are on Applications.
8. **The card shows the holder's photo**: the chip's when a chip was read, else the live photo of the identity check, never the picture of a
   page. It also stands at the top of My profile. Not in Google Wallet, not printed.
9. **A country that charges nothing shows no amount**, and the application page no longer shows the technical name of the service.
   The list of authorisations on the card page still does.

## Consequences and limits

- Anyone can find out whether an address has an account in a country. Ahmad accepted this.
- Android offers face unlock to apps only where the phone classes it as strong. Where it does not, the fingerprint or the PIN is used.
- Without "Remember me" the password comes back after 12 hours, also with the unlock on.
- The unlock was checked on an emulator with a PIN (turned on, asked at the start, screen lock removed), not yet with a fingerprint or a face on a real phone (O72).
- On the web there is no unlock; a browser would need passkeys.

## Alternatives considered

- **A VNTI PIN**: rejected; one more secret to store and guess.
- **E-mail first, then the password** and **a dark design**: not chosen by Ahmad.
