# ADR-026: Wallet issuance profile and mobile app framework

Status: Accepted as an assumption (14 December 2026). Ahmad asked for the roadmap to be finished without per-step questions and can overturn this; see docs/handover/assumptions-and-open-items.md A13.
Date: 14 December 2026
Deciders: recorded by the implementation thread on the recommended option; owner Ahmad

## Context

FR-CRE-008 needs a native mobile app with a standards-based wallet, issuance by OpenID4VCI so other conformant wallets work, SD-JWT VC for remote presentation, ISO mdoc for proximity, OpenID4VP for presentation and a Token Status List, "subject to the publication status of those specifications at decision time". FR-CRE-009 asks for offline verification with signed, time-bounded status. ADR-009 left the final choice to this point. The mobile framework is not in the approved stack.

Publication status checked on 14 December 2026:

| Specification | Status | Source |
|---|---|---|
| OpenID for Verifiable Credential Issuance 1.0 | Final, 16 September 2025 | openid.net/specs/openid-4-verifiable-credential-issuance-1_0.html |
| SD-JWT (RFC 9901) | RFC, November 2025 | rfc-editor.org/rfc/rfc9901 |
| SD-JWT VC | Internet-Draft -28, in the RFC Editor queue, no RFC number | datatracker.ietf.org/doc/draft-ietf-oauth-sd-jwt-vc |
| Token Status List | Internet-Draft -21, in the RFC Editor queue, no RFC number | datatracker.ietf.org/doc/draft-ietf-oauth-status-list |
| .NET MAUI on .NET 10 | Supported: Android 5.0 (API 21) or later, iOS 12.2 or later; templates recommend API 24 | learn.microsoft.com/dotnet/maui/supported-platforms?view=net-maui-10.0 |

## Decision

1. Credential: each destination node issues an SD-JWT VC (`typ` and format `dc+sd-jwt`, `vct` `urn:vnti:credential:destination-authorisation:1`, shared by every destination). Always visible: `iss`, `nbf`, `exp`, `vct`, `cnf`, `status`, destination and product. Selectively disclosable: authorisation number, given names, surname, document number, document issuing country. No pairwise subject id goes into the wallet credential. Holder binding by `cnf.jwk` (P-256).
2. Issuance: OpenID4VCI 1.0 pre-authorised code flow, the node acting as its own authorisation server. Endpoints on each node: `/.well-known/openid-credential-issuer`, `/.well-known/oauth-authorization-server`, `/.well-known/jwt-vc-issuer`, `/oid4vci/token`, `/oid4vci/nonce`, `/oid4vci/credential`. The offer (`openid-credential-offer://?credential_offer=...`) is created by the node on grant, reinstatement and re-link, carried to the Hub in the signed status message and shown only to the signed-in traveller. A code is single use and valid for 30 days or until the authorisation ends; issuing a credential creates a fresh offer for another device; suspension, revocation, expiry and document change withdraw it. Only hashes of codes, access tokens and nonces are stored.
3. Status: one Token Status List per node at `/statuslists/1`, 2 bits per entry (VALID, INVALID, SUSPENDED), at least 1024 entries, `ttl` 5 minutes and `exp` 24 hours. A verifier refreshes after `ttl` when online and may rely on a cached list offline until `exp` (FR-CRE-009). Each authorisation gets an index from a database sequence, never reused.
4. Library: `Vnti.Credentials` implements SD-JWT, the SD-JWT VC profile, key proofs, presentations with Key Binding and the status list for issuer, holder and verifier. It has no VNTI dependency so a mobile wallet or a border verifier can use it; Infra may reference it (dependency rule amended).
5. Mobile framework (assumption): .NET MAUI, because it is the only option inside the approved .NET stack and the wallet can reuse `Vnti.Credentials` unchanged. ePassport chip reading uses the platform NFC APIs through MAUI's platform code, because MAUI has no NFC abstraction.

## Consequences

- Conformant third-party wallets that support OpenID4VCI 1.0 pre-authorised codes and SD-JWT VC can hold VNTI credentials, subject to the deviations below.
- When SD-JWT VC or the Token Status List receive RFC numbers, the profile must be checked against the published text; `typ` and claim names used here are those of the current drafts.
- Presentation (added 14 December 2026): OpenID4VP 1.0 (final, July 2025), the subset VNTI needs. The node runs the verifier for its registered verifiers: a cross-device request passed by value in an `openid4vp://` URI, Client Identifier Prefix `redirect_uri` (unsigned request; client id = response URI), response mode `direct_post` to `/oid4vp/response`, and a DCQL query for one `dc+sd-jwt` credential asking only for the verifier's claim set. The Key Binding JWT audience is the full client id including the prefix (OpenID4VP 1.0 section 5.9.1) and its nonce the request nonce. The state is single use; the outcome is protected, held for the verifier and purged after a day. Signed requests (x509 prefixes), the Digital Credentials API and encrypted responses are not implemented.
- Wallet app (added 14 December 2026): `Vnti.Wallet.Core` (in the solution, no server dependency, enforced by an architecture test) runs the wallet side of both protocols: it reads the offer (by value or by reference; offers that need a `tx_code` are refused), the issuer and authorisation server metadata at the well-known URIs (RFC 8414 path insertion), redeems the code, takes a `c_nonce` from the nonce endpoint, proves a new P-256 key per credential so two destinations cannot link a traveller by key, and verifies the issued credential against the issuer's `jwt-vc-issuer` keys and its `cnf` binding before storing it. For OpenID4VP it matches the request against stored credentials by `vct`, shows the response URI's origin as the only verifier identity the `redirect_uri` prefix gives, refuses to disclose a claim the request did not ask for, and can decline with `access_denied`. Plain http is refused unless enabled for the local stack. The .NET MAUI app (`Platform/Mobile/Vnti.Wallet.App`) adds the screens, SecureStorage-backed key and credential stores and the `openid-credential-offer` and `openid4vp` deep links; it is outside `Vnti.slnx` and built by its own CI job.
- Not built in this release: onboarding and ePassport NFC reading in the app, a QR scanner (links are opened or pasted), hardware-bound holder keys, iOS builds (need a Mac), ISO mdoc and proximity presentation, `tx_code`, DPoP, wallet attestation and PAR. These are required by the OpenID4VC High Assurance Interoperability Profile (HAIP 1.0), so VNTI is not HAIP-conformant yet. Issuer signatures use RS256 from the existing credential key; HAIP expects ES256, which needs an EC credential key per node.
- `Holder` takes an exportable `ECDsa`; a wallet that keeps its key in the Secure Enclave or Android Keystore needs a signing callback instead. This is a small API change in the library.

## Alternatives considered

- Native Kotlin and Swift: best platform access, but two codebases outside the stack and no reuse of the C# credential library.
- Flutter or React Native: one codebase, but a new language and toolchain outside the stack.
- Authorisation code flow with the Hub as authorisation server: needs traveller login inside the wallet and a cross-deployment trust design; the pre-authorised code carried in the already-authenticated traveller portal is simpler for the pilot.
- One status list at the Hub: contradicts per-destination issuance and the destination's own root of trust (ADR-002).
