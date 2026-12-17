# ADR-052: One government portal, no separate operations console

Status: Accepted for implementation (Ahmad, 17 December 2026, 13:34 UTC); the sign-in model (decision 3) is an overturnable assumption while his answer on it is open
Date: 17 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-031 (each country had a traveller portal, an operations console and a government portal), ADR-044 (`Vnti.Admin` as console plus commands), ADR-029 and ADR-046 (console styling)

## Context

Ahmad (13:34 UTC):

> "i think no need for the Operations console it should be within the same goverment portal just with RBAC/ABAC its easier for us and will unify the technology , and for the admin seeding data, database realtionship this is pure technical so it can be there"

Before this ADR each country ran three staff-facing or public front ends:

- the traveller portal (SvelteKit, against the home service);
- the government portal (SvelteKit, against the National Node: case work, products, workflows, staff, integration clients, settings);
- the operations console (`Vnti.Admin`, Blazor Server, against the home service: duplicate review, identity continuity, data requests, trust store, profile staff, outbound integrations, audit chains), English only.

The home service and the node are separate deployments with separate databases and separate staff account stores (ADR-031). Home staff are "platform" accounts (`/auth/v1/platform/login`, roles `platform-reviewer` and `platform-admin`); node staff are node accounts (`/auth/v1/login`, roles `officer`, `supervisor`, `country-admin`). The separation is deliberate: a foreign destination's case data and a country's own citizens' profiles have different legal bases and controllers.

## Decision

1. **No operations console.** Its seven screens move into the government portal as a *Citizen profiles* section, in English and Arabic: Duplicates, Identity continuity, Data requests, Trust store, Profile staff, Integrations, Audit. The Blazor console, its HTML, CSS and fonts are deleted.
2. **`Vnti.Admin` keeps the technical commands only** (`migrate`, `dev-setup`, `seed`, `trust`), as AMAN's `Aman.Admin`: a console application without a user interface. Compose and the Helm platform chart no longer run it as a service; the migration job still uses it.
3. **One sign-in, two accounts behind it (assumption, decision card open).** The government portal has one sign-in form. It signs in to the node and to the home service in parallel with the same e-mail and password, keeps each session in its own cookies (`vnti_` and `vnti_home_`) and shows the sections each session's permissions allow. Accounts, roles, lockout, invitations and audit stay in each store. A person who works in both sections has two accounts. The invitation page asks which section the invitation is for.
4. **Permissions are evaluated per session.** Navigation and every server action of the Citizen profiles section check the home session's permissions; case pages check the node session's permissions. A permission code that exists in both stores (for example `audit.read`) never crosses: the portal reads it from the session of the section being used, and the API enforces it again.
5. **Deployment.** The government portal gets `HOME_API_URL` (compose: `http://home-<cc>:8080`; Helm: `http://home-api-main`). Local ports 5400 to 5408 and the hosted `ops-<cc>` sub-domains are gone. The development test-user list of the government portal shows both the node and the home staff (`VNTI_TEST_USERS_FILE` takes a comma-separated list).

## Options considered for decision 3

| Option | Effect | Why not chosen as the default |
|---|---|---|
| One sign-in, two accounts behind it (chosen) | No change to the API, the account stores or their audit; the portal is only a client of both | A person with both jobs keeps two passwords |
| One staff account per country, the home service trusts the node's sign-in | One account and one password | The home service would accept tokens issued by the case store, so an administrator of case work could grant profile access; the stores' separation (ADR-031, CLAUDE.md 4) weakens. Needs its own ADR if chosen |

"RBAC/ABAC" in the request: VNTI already has role-based permissions with per-user grants and denials for a period (ADR-039). Attributes that limit what a staff member sees (country of the deployment, the section's store) come from which session and which API the request goes to. No new attribute engine is introduced.

## Consequences

- One front-end technology for staff (SvelteKit); the officer and administrator screens and the profile screens share one design and both languages. Open item O23 loses its first half (console in Arabic).
- One fewer .NET process per country (nine in the default stack).
- The portal holds up to two sets of session cookies. Sign-out clears both.
- The home service's own sign-in endpoints are unchanged, so the earlier console's users keep their accounts; only the address they use changes.
- Hosted demos lose the `ops-<cc>` names; DNS wildcard records are unaffected.
