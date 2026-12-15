# ADR-037: Home-country visibility of applications

Status: Accepted and built (15 December 2026). Decision 1 was built first; Ahmad chose the per-country option for decision 2 at 14:04 UTC, and it is built as described in "Decision 2 as built". It follows change 6 of the re-run investment review (15 December 2026), which Ahmad asked to apply ("start the implementation", 13:36 UTC).
Date: 15 December 2026

## Context

Since ADR-031 the traveller's home service (the member country where they registered) builds and sends every destination application. It therefore sees:

- which destinations the traveller applies to;
- the answers to each destination's questions;
- the employer details and the financial assertions it derives from documents in its own vault.

The review rates this a medium risk. Travellers wary of their own government may be deterred, and some destinations may want their questions kept from the home country. ABTC has the same property: the home economy sees its citizens' applications. VNTI's direct-application design (A46) did not require it.

What the home service cannot avoid seeing: the profile, the passport and the identity checks, because it performs them (ADR-030), and the fact that an application to a destination exists, because it routes it and takes the payment status back.

## Decision

1. **Say it in the consent (built).** The submission consent in the traveller portal (English and Arabic) and the Android app now states that the VNTI service of the country where the traveller registered sends the applications and can see which destinations they apply to and what they send.
2. **Sealed destination answers, per home country (accepted 14:04 UTC).**
   - A node publishes an encryption key (ECDH-ES on P-256), signed into its member list entry like its other keys (ADR-032 B3).
   - The answers, the employer and any free text for a destination are encrypted to that key as a JWE. The home service stores and forwards the JWE without the key to open it, and the node decrypts it on intake.
   - It is turned on per home country (`Home:SealedAnswers`), because the review frames it as "where the home country agrees".
   - Real protection depends on where the encryption happens:
     - **Android app:** the app encrypts before sending, so the home service never holds the plain answers.
     - **Traveller portal:** the portal is served by the home country, so the answers reach its server in the form post. It can only encrypt them on receipt and never store them in clear. That protects stored data and staff access, not a home operator that changes its own code.
   - What it does not cover: financial assertions (derived at home from its own vault), the identity checks, and the fact that an application exists.

## Decision 2 as built

- **Key.** Each node has a P-256 key for sealed answers (`Federation:AnswerKeyPemPath`). Its public half is in the node's trust entry, signed by the country root, with `use` "enc" and `alg` "ECDH-ES". The registry keeps encryption keys apart from signing keys, so they are never used to verify a signature. A revocation of its key id withdraws it, as for any key.
- **Format.** The answers are a compact JWE using ECDH-ES with A256GCM (`Vnti.Credentials.SealedAnswers`, over the existing `EcdhEsJwe`). The plaintext is `{"product": code, "answers": {...}}`. The node refuses sealed answers that were given for another product.
- **Setting.** Sealing is switched on per home country with `Home:SealedAnswers`. In the demo, only Jamaica turns it on, so both behaviours can be shown.
- **Home service.**
  - **Answers sent in clear (portal):** the home checks the required answers, seals them on receipt, and stores and queues only the JWE. `destination_draft.answers_json` stays `{}`, and `sealed_answers` holds the JWE (Vault migration 0021).
  - **Answers the app sealed:** the home accepts them whatever the setting. It checks only that they use the destination's current key id. The destination checks the required answers on intake.
  - **Renewal:** the stored JWE is sent again. If the destination has changed its key since, the traveller enters the answers again.
- **Contract.** `SubmissionPackageV1.SealedAnswers` is optional and is sent with an empty `Answers`. Nodes accept both forms. A node without the key turns sealed answers away with the reason `answers-unreadable`.
- **App.** `GET /answer-keys` on the home service (public) returns, for each node, the key and its signed entry, and says whether the home seals answers. When it does, the Android app seals the answers before sending them.
- **Not sealed:**
  - The employer. It is in the traveller's profile at home anyway.
  - The answers to an officer's information request.
  - Financial assertions, identity checks, and the fact that an application exists (see above).
- **Known limit (O13).** The app takes the key from its home service and does not yet check the signed entry against country roots pinned in the app. A home operator that deliberately served its own key could therefore still read app-sealed answers. Stored data and staff access are protected either way.

## Why decision 2 waited at first

- It adds a key type and a member-list field, changes the intake contract (`SubmissionPackageV1` would carry a JWE in place of `Answers` and `Employer`), and needs key rotation rules.
- Its protection is partial in the portal, as described above.
- Whether a home country agrees to it is a negotiation point, not a technical default.

CLAUDE.md asks for design before a large change. This ADR is that design. Building it is about one round of work once Ahmad confirms it.

## Consequences

- Consent text, with the notice version recorded on each consent (Vault migration 0020).
- A new node key in the trust entry, `SubmissionPackageV1.SealedAnswers`, `Home:SealedAnswers`, `GET /answer-keys`, and sealing in the app (Vault migration 0021).
- Each home country's agreement to sealing is a negotiation item. Pinning country roots in the app is open item O13.
