# ADR-037: Home-country visibility of applications

Status: Decision 1 accepted and built (15 December 2026); decision 2 **proposed**, not built, for Ahmad's choice. It follows change 6 of the re-run investment review (15 December 2026), which Ahmad asked to apply ("start the implementation", 13:36 UTC).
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
2. **Sealed destination answers, per home country (proposed).**
   - A node publishes an encryption key (ECDH-ES on P-256), signed into its member list entry like its other keys (ADR-032 B3).
   - The answers, the employer and any free text for a destination are encrypted to that key as a JWE. The home service stores and forwards the JWE without the key to open it, and the node decrypts it on intake.
   - It is turned on per home country (`Home:SealedAnswers`), because the review frames it as "where the home country agrees".
   - Real protection depends on where the encryption happens:
     - **Android app:** the app encrypts before sending, so the home service never holds the plain answers.
     - **Traveller portal:** the portal is served by the home country, so the answers reach its server in the form post. It can only encrypt them on receipt and never store them in clear. That protects stored data and staff access, not a home operator that changes its own code.
   - What it does not cover: financial assertions (derived at home from its own vault), the identity checks, and the fact that an application exists.

## Why decision 2 waits

- It adds a key type and a member-list field, changes the intake contract (`SubmissionPackageV1` would carry a JWE in place of `Answers` and `Employer`), and needs key rotation rules.
- Its protection is partial in the portal, as described above.
- Whether a home country agrees to it is a negotiation point, not a technical default.

CLAUDE.md asks for design before a large change. This ADR is that design. Building it is about one round of work once Ahmad confirms it.

## Consequences

- Built now: consent text only; no contract or data change.
- If decision 2 is accepted: new node key and member list field, `SubmissionPackageV1` gains `SealedSection` (JWE), the nodes accept both forms during rollout, and the app and portal seal as described. The hand-over gets an open item for each home country's agreement.
