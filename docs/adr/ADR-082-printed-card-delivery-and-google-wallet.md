# ADR-082: The printed card is ordered with a delivery address; Add to Google Wallet in the app

- Status: Accepted for implementation (Ahmad, 25 December 2026, 08:30 UTC: the portal's Print is not the printed card; it must
  "navigate you to add the delivery address and will be delivered for that address, this action should be after the card status
  completed, also in the mobile we should have add to wallet"). Details are assumptions A446 to A450, open item O61
- Date: 25 December 2026
- Amends: ADR-035 (first card printed by itself), ADR-049 decision 8 (automatic or on request)

## Context

The first card was printed as soon as every country had decided, without any address, so a bureau could not deliver it. The
portal's Print button only opened the browser's print window.

## Decision

1. **The traveller orders the printed card** on the web or in the app, with a delivery address and phone number. The fields and
   checks are those of the profile's address, which fills them in; the order does not change the profile.
2. **When**: the card is issued and no country of an application is still undecided or unpaid. One order at a time. A further
   order is the next version of the card and replaces the earlier one.
3. **Nothing prints by itself.** The country setting "issue and print automatically / print when asked" is removed.
4. **The bureau receives the address** with the order (`CardPrintRequest.delivery` in `business.proto`). What an order holds,
   the passport number included, is now encrypted in the database; it was plain text.
5. **Google Wallet**: in the Android app, the card page offers "Add to Google Wallet" with Google's own button, as its
   [brand rules](https://developers.google.com/wallet/generic/resources/brand-guidelines) require. It first says what Google receives and
   asks for agreement. The home service then signs a link with a generic pass
   ([Google, working with JWTs](https://developers.google.com/wallet/generic/use-cases/jwt)): name, card number, countries
   with end dates, and a note that it is not a travel document. Never the passport number, birth date or photo.
6. **Settings per home service**: `PhoneWallet:IssuerId` and `PhoneWallet:ServiceAccountKeyPath`. Without them the local and
   demo stacks open a simulator page (`PhoneWallet:SimulatorUrl`) that shows the pass; without either, the button is not there.

## Consequences

- **The copy in Google Wallet is a snapshot.** It does not show a later suspension or revocation. The pass and the consent say
  so, and it ends with its last country. Updating or expiring passes needs Google's REST interface (O61).
- Personal data leaves the country's service for Google, only when the traveller asks. Each government has to accept that
  before the setting is filled in.
- Until Google approves an issuer account, only its test accounts can save passes, marked "[TEST ONLY]"
  ([Google, publishing access](https://developers.google.com/wallet/generic/test-and-go-live/request-publishing-access)).
- Apple Wallet is not built; iOS follows later.

## Alternatives considered

- **Print at once to the profile's address**: many profiles have none, and the traveller would not have chosen it.
- **Google's Android SDK**: another dependency; the link opens the same screen.
