# ADR-056: Provider pages in the simulator that look like the real thing

Status: Accepted for implementation (Ahmad, 17 December 2026, 16:13 UTC)
Date: 17 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-033 R2 (national ETA link), ADR-034 (destination identity provider), ADR-032 (payments), FR-MOV simulators

## Context

Ahmad (16:13 UTC), after reading open item O30:

> "Payment, identity, national ETA and movement-feed callbacks still prove themselves with signatures, not integration-client roles. Make a UI pages that will show as a real payment for example but it will call the simulation payment and like wise for the others if they need pages"

Before this ADR the simulator (`Platform/Simulation/Vnti.Simulation.Api`) had plain pages for the checkout (two buttons, Pay or Decline) and the identity session (three buttons). The national ETA system and the border and airline feeds had JSON routes only, so a demo needed curl.

## Decision

1. **Hosted checkout of a fictional provider, "SimPay"** (`/pay/{id}`, list at `/payments`). Order summary with the merchant country and amount; card form; simulator test cards; a simulated 3-D Secure step ("SimBank", code 123456, three wrong codes decline); decline with retry or return; cancel back to the merchant. The card fields have **no `name` attribute** and the page accepts only the three test numbers, which start with 9 (ISO/IEC 7812 national assignment, issued by no card network). Only the outcome is posted, to the existing completion, which sends the signed webhook to the merchant node. A second post does not complete the checkout again.
2. **Identity check of a fictional provider, "SimID Verify"** (`/identity/{id}`, list at `/identity`). Four steps: consent, passport chip read (animated PACE, DG1, DG2, Passive Authentication, then the holder's data), selfie with liveness prompts, send. No camera is used and no image is taken; the result (pass, low face match, liveness fails) is chosen in a marked simulator box. The result page tells the traveller what happens next and shows the HTTP status the destination returned.
3. **National ETA console** (`/national-console`): per member country, the authorisations the node linked to the national system, with search; revoke or suspend one with a reason, or revoke any number by hand. The national system marks its own copy once the node accepts the signed revocation.
4. **Border and airline console** (`/border-console`): per member country, the authorisations the node sent to the border system ("Use" fills the forms), and forms for a crossing (direction, checkpoint, local time and zone, correction or reversal), an airline event (CheckedIn to Cancelled) and a booking.
5. Both consoles show **what the node answered** (status and body) for each action. They call the same functions as the JSON routes, so the callbacks stay as they are: HMAC signed with the country's pilot secret.
6. The index page becomes a set of tiles; every page carries the striped "SIMULATOR, synthetic data only" banner and a fictional provider name. No real provider's name, logo or layout is used.

## What this does not change (open item O30)

The callbacks still prove themselves with signatures, not integration-client tokens. That is the norm for payment and identity providers, who cannot sign in to each country's node: they sign each webhook with a shared secret. Government feeds (national ETA, border, airline) could move to integration-client tokens when a country asks; that is a change to the integration API, not to these pages.

## Consequences

- A demo can run end to end in a browser: pay, verify identity, revoke at the national system, record a crossing, and see the node's answer.
- No real card number or image can reach the simulator through these pages.
- In memory only: the consoles' logs and the simulator's records reset when the simulator restarts.
- Tests: `SimulatorPagesTests` (checkout posts no card fields and completes once; consoles' feeds accepted by the node, unknown national reference answered 404, not 401).
