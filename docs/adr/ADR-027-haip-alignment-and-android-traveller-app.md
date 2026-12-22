# ADR-027: HAIP alignment and the Android traveller app

Status: Accepted for implementation (15 December 2026). Ahmad set the round: Android only, server-side HAIP items included, full traveller app (decision card, 15 December 2026). Supersedes the "not built" list of ADR-026 for the items below.
Date: 15 December 2026
Deciders: Ahmad (scope); design recorded by the implementation thread

## Context

ADR-026 shipped issuance (OpenID4VCI 1.0 pre-authorised code), presentation (OpenID4VP 1.0, unsigned `redirect_uri` requests, `direct_post`) and a wallet-only MAUI app. It recorded that VNTI was not conformant with the OpenID4VC High Assurance Interoperability Profile (HAIP) 1.0. HAIP 1.0 is Final (December 2025, openid.net/specs/openid4vc-high-assurance-interoperability-profile-1_0-final.html). Its requirements that touch VNTI, as read on 15 December 2026:

| HAIP 1.0 | Requirement |
|---|---|
| 4, 4.2 | Issuer supports the authorisation code grant, PKCE with S256, PAR where applicable, RFC 8414 metadata, a scope per credential configuration, credential offers same-device and cross-device |
| 4 | DPoP (RFC 9449) for sender-constrained access tokens, including `DPoP-Nonce` |
| 4.4.1 | Wallets use and issuers require OAuth client authentication at PAR and token; wallet attestation (OpenID4VCI Appendix E format) carries its signing certificate in `x5c`; `sub` is shared by all instances of the wallet; PAR `client_id` equals `sub` |
| 4.5.1 | Wallets support key attestations; the signing certificate is in `x5c`, not self-signed, without the trust anchor |
| 4.1 | `nonce_endpoint` present when key binding is used; `batch_credential_issuance` indicated |
| 5, 5.1 | Verifier: `vp_token`, DCQL, signed requests by JAR with `request_uri` and the `x509_hash` client identifier prefix, response mode `direct_post.jwt`, response encryption with ECDH-ES on P-256 and both A128GCM and A256GCM, ephemeral keys per request |
| 6.1, 6.1.1 | SD-JWT VC `dc+sd-jwt`, compact serialisation, `cnf.jwk`, status list with a unique unpredictable index, X.509 key resolution: issuer certificate chain in `x5c` without the trust anchor; status list token signed the same way |
| 7 | ES256 supported everywhere |

The pre-authorised code grant and `tx_code` are not part of HAIP; they remain OpenID4VCI 1.0 features (section 4.1.1 `tx_code` with `input_mode`, `length`, `description`; token parameter `tx_code`). OAuth attestation-based client authentication is draft-ietf-oauth-attestation-based-client-auth (draft -12, October 2026): headers `OAuth-Client-Attestation` (`typ` `oauth-client-attestation+jwt`, claims `sub`, `exp`, `cnf`, `iat`) and `OAuth-Client-Attestation-PoP` (`typ` `oauth-client-attestation-pop+jwt`, claims `aud`, `jti`, `iat`, optional `challenge`), challenge via `challenge_endpoint` or `OAuth-Client-Attestation-Challenge`. It is a draft and must be rechecked before production.

Android key attestation (developer.android.com, "Verify hardware-backed key pairs with key attestation", read 15 December 2026): a Keystore key's certificate chain ends at a Google root; Google lists the roots (a new ECDSA P-384 root signs chains from 1 February 2026) and publishes them at `https://android.googleapis.com/attestation/root`, with a revocation list at `https://android.googleapis.com/attestation/status`. Android also documents an `android_keystore_attestation` proof type for issuers that verify those chains directly.

## Decision

### Issuer (each National Node)

1. **ES256 and X.509.** Each country runs a credential CA (an offline root, the trust anchor, published in the trust bundle as `credentialRoots` and pinned like the federation roots, ADR-023). The node signs SD-JWT VCs and its status list token with an ES256 key whose certificate the country CA issued; the JOSE header carries `x5c` (leaf and intermediates, never the root). `/.well-known/jwt-vc-issuer` keeps serving the JWKS so credentials issued with RS256 before this change verify until they expire. `Vnti.TrustTool` gains commands to create the CA and issue the node certificate; the pilot creates them at stack start.
2. **DPoP.** The token endpoint requires a DPoP proof and binds the access token to its key (`cnf.jkt`, token type `DPoP`); the credential endpoint requires `Authorization: DPoP` and a proof with `ath`. The node issues `DPoP-Nonce` values and answers `use_dpop_nonce` when a proof lacks a current one. Bearer tokens are no longer accepted for issuance.
3. **Authorisation code flow.** New endpoints: PAR (`/oid4vci/par`), authorisation (`/oid4vci/authorize`) and the token endpoint for `authorization_code` with PKCE S256 (plain refused). The node has no traveller login, so the authorisation endpoint sends the browser to the Hub traveller portal, which authenticates the traveller, shows which authorisation is being added and returns a single-use assertion JWS signed with the Hub federation key (audience the node, subject the traveller's pairwise subject for that destination, ADR-004). The node maps the subject to its authorisations and continues the flow. The scope `vnti_destination_authorisation` maps to the one credential configuration; `issuer_state` in an offer names the authorisation.
4. **Client authentication.** PAR and token require attestation-based client authentication. `client_id` is the wallet's shared identifier (`sub`), never a per-instance value. A node accepts wallet attestations from wallet providers listed in the trust bundle (`walletProviders`, X.509 roots). Conformant third-party wallets can be admitted by adding their provider root.
5. **Key attestation.** The credential endpoint accepts a `jwt` proof whose header carries `key_attestation` (OpenID4VCI Appendix D, `typ` `key-attestation+jwt`) from a listed wallet provider, and the node records the attested `key_storage`. A product does not depend on it in this round; a country can require a minimum level per deployment (`Wallet:MinimumKeyStorage`).
6. **Pre-authorised code stays**, now with `tx_code` when the offer is shown on a different device (the portal's QR code): a 6-digit numeric code sent by email, five wrong tries void the offer. Offers opened inside the signed-in app use the authorisation code flow.

### Wallet provider (Hub)

7. The Hub acts as wallet provider for the VNTI app. The app creates a P-256 instance key in Android Keystore (StrongBox when present) with a Hub challenge; the Hub verifies the Android key attestation chain to the pinned Google roots, the revocation list, the challenge, the package name and signing certificate digest, and the verified boot state, then issues short-lived (24 hours) wallet attestations and key attestations signed by its wallet provider key (certificate from an operator wallet provider CA). The pilot and CI use a test attestation root in place of Google's, set per deployment; production pins Google's. An emulator without hardware attestation is refused in production and accepted with `key_storage` `software` only where the deployment allows it.

### Verifier (each National Node, OpenID4VP)

8. Requests are signed (JAR, `typ` `oauth-authz-req+jwt`) and passed by `request_uri`; the client identifier prefix is `x509_hash` over the verifier certificate issued by the country credential CA. Responses use `direct_post.jwt`: the wallet encrypts the response to a per-request ephemeral P-256 key (ECDH-ES, A128GCM or A256GCM). The unsigned `redirect_uri` variant stays for one release behind a per-verifier flag so existing verifiers can move.

### Android traveller app

9. Same `.NET MAUI` app (ADR-026), extended from wallet to full traveller app, Android only in this round: registration with the email code, sign-in with tokens in SecureStorage, profile and name variants, passport entry by the MRZ fields, chip reading by NFC, identity verification through the KYC port (simulator token in the pilot; the provider SDK replaces it), catalogue, multi-destination submission with consent, fee payment in the browser with return to the app, application tracking, answers to information requests, withdrawal and reconsideration, and the wallet (issuance by the authorisation code flow, presentation, QR scanning, deep links).
10. **ePassport chip.** *(Amended by ADR-075: with a real identity check DG2 goes to the home service, is compared and is not stored.)* A new library `Vnti.Mrtd` (no platform dependency, like `Vnti.Credentials`) implements ICAO Doc 9303 part 11 access control and secure messaging: BAC, PACE with Generic Mapping (ECDH) on the standardised curves (parameter IDs 8 to 18) with 3DES and AES-128/192/256, reading EF.CardAccess, EF.COM, EF.SOD, DG1 and DG2, extended offsets by odd-INS READ BINARY. Android supplies only the `IsoDep` transport. The app sends only EF.SOD and DG1 to the Hub, which runs Passive Authentication as today (FR-ID-015) and refuses any other data group; DG2 stays on the phone and is only shown to the traveller (implementation choice: the face comparison in the pilot runs inside the KYC port, so the Hub has no use for the chip photo, and not sending it keeps a biometric off the server). The MRZ is read from the data page by on-device text recognition (ML Kit Text Recognition) or typed; the access key is stored in SecureStorage per passport. Tests run against a simulated chip in the library, including the Doc 9303 worked examples. Chip Authentication and Active Authentication are not in this round, and the elliptic curve arithmetic is not constant time (acceptable for the reader side, where the only secret is the session's own ephemeral key).
11. **QR scanning** uses `BarcodeScanning.Native.Maui` 3.1.0 (MIT, ML Kit on Android; supports net10.0-android) for offers and presentation requests; links can still be pasted.
12. **Holder keys** move to Android Keystore (non-exportable, StrongBox when present, otherwise TEE) through an `ECDsa` subclass backed by the Keystore key, so `Holder` and the JOSE code are unchanged; each key is created with the issuer's attestation challenge and its chain goes to the Hub for a key attestation. The software store remains for unit tests and non-Android builds.
13. **Traveller portal consent page** (`/wallet/authorize`): the node's authorisation endpoint redirects here; the traveller signs in and picks the granted authorisation to add; the portal asks the Hub to approve the request. The portal can also e-mail the `tx_code` for an offer shown as a QR code.
14. **Phone-reachable local stack**: `DevSetup --public-host=<LAN address>` writes every public URL with that host so a phone on the same network can reach the Hub, nodes, simulators and portal.

## Consequences

- With 1 to 8, VNTI follows HAIP 1.0 for SD-JWT VC issuance and remote presentation, except for what remains open: ISO mdoc, the Digital Credentials API, batch issuance (one credential per request is advertised), signed issuer metadata, and same-device presentation redirects.
- Two new trust-bundle sections (`credentialRoots`, `walletProviders`) and a test attestation root per non-production deployment.
- Nothing in this round has been run on a physical device or a real passport; the chip code is tested only against the simulated chip and must be tested with real passports before use. The Android APK is built only in CI (the Android SDK cannot be downloaded in the cloud development container).
- The Android manifest allows cleartext HTTP so the app can reach a local stack; a production build must turn it off (hand-over A41).
- iOS waits (no Mac); the iOS project stays in the tree but is not built.

## Alternatives considered

- Keep only the pre-authorised code flow: simpler, but HAIP requires the authorisation code grant and client authentication.
- Hub as the authorisation server for every node: one login, but the issuer would no longer control its own tokens, against ADR-002.
- Let each node verify Android key attestation chains directly (`android_keystore_attestation`): no wallet provider needed, but every node would have to track Google roots, revocation and the app's signing digest, and third-party wallets would need a different path. Kept as a possible later addition.
- A third-party NFC library: none was found for .NET that covers PACE without a native dependency; the access protocols are small enough to implement and test against the specification.
