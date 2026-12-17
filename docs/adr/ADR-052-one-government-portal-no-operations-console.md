# ADR-052: One government portal, no separate operations console

Status: Accepted for implementation (Ahmad, 17 December 2026, 13:34 UTC; decision card 13:50 UTC: "One staff account per country")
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

1. **No operations console.** Its screens move into the government portal as a *Citizen profiles* section, in English and Arabic: Duplicates, Identity continuity, Data requests, Trust store, Integrations, Audit. Profile staff are no longer administered separately (decision 3). The Blazor console, its HTML, CSS and fonts are deleted.
2. **`Vnti.Admin` keeps the technical commands only** (`migrate`, `dev-setup`, `seed`, `trust`), as AMAN's `Aman.Admin`: a console application without a user interface. Compose and the Helm platform chart no longer run it as a service; the migration job still uses it.
3. **One staff account per country (Ahmad's choice, 13:50 UTC).** Every staff member of a country, case work or citizen profiles, has one account in the country's staff store at the node, signs in once in the government portal and is administered on the *Staff* and *Roles* pages. New node permissions `profiles.duplicates`, `profiles.data-requests`, `profiles.trust-store`, `profiles.audit` and `profiles.integrations` (module *Citizen profiles*) and two built-in roles, `profile-reviewer` and `profile-admin`, carry the profile work; any custom role or time-bound exception (ADR-039) can include them.
4. **The home service accepts its own country's staff tokens.** Configured by `Home:CountryStaff` (the node's issuer, audience and internal JWKS address), the home service validates a bearer token from that issuer like its own (RS256, `at+jwt`, lifetime, key from the node's JWKS, refreshed every 5 minutes and on an unknown key at most every 30 seconds). It accepts the token only when it names the home service's country and a staff role (not a traveller, verifier or integration client), and then replaces its permissions: each `profiles.*` permission becomes the home permission its endpoints check (`dedup.review`, `data-requests.decide`, `trust-store.manage`, `audit.read`, `platform.staff`); every other permission is dropped. So the node's own `audit.read`, `users.manage` or case permissions never open the profile store. Refusals are audited (`authentication.rejected`). The portal calls the home service with the same session; a refresh always goes to the node.
5. **Deployment.** The government portal gets `HOME_API_URL` (compose: `http://home-<cc>:8080`; Helm: `http://home-api-main`); the home service gets `Home__CountryStaff__Issuer`, `__Audience` and `__JwksUrl` (compose: `http://node-<cc>:8080/.well-known/jwks.json`; Helm: `http://node-api-main/...`). Local ports 5400 to 5408 and the hosted `ops-<cc>` sub-domains are gone. The demo seeds two profile reviewers and two profile administrators per country at the node (`reviewer@`, `reviewer2@`, `profiles-admin@`, `profiles-admin2@<cc>.vnti.test`).
6. **Home platform accounts stay in code, unused by the portal.** The home service keeps its own sign-in and platform accounts (tests and earlier stacks use them); removing them is open item O28.

## Options put to Ahmad for decision 3

| Option | Effect | Why not chosen as the default |
|---|---|---|
| One sign-in, two accounts behind it (recommended, not chosen) | No change to the API or the account stores | A person with both jobs keeps two accounts and two passwords |
| One staff account per country, the home service trusts the node's sign-in (chosen by Ahmad) | One account, one password, one administration | The node's administrators can now grant citizen profile access: a country administrator with `roles.manage` or `users.manage` can give a profile role. Mitigated, not removed: profile access needs an explicit `profiles.*` permission, the data still lives only in the home store, and every role change and every home action is audited. The two stores' data stays separate |

"RBAC/ABAC" in the request: VNTI already has role-based permissions with per-user grants and denials for a period (ADR-039). Attributes that limit what a staff member sees (country of the deployment, the section's store) come from which session and which API the request goes to. No new attribute engine is introduced.

## Consequences

- One front-end technology for staff (SvelteKit); the officer and administrator screens and the profile screens share one design and both languages. Open item O23 loses its first half (console in Arabic).
- One fewer .NET process per country (nine in the default stack).
- One session per staff member; sign-out ends it for both sections.
- Earlier console users (home platform accounts) need a staff account at the node with a profile role; the home service's own sign-in remains but no portal uses it (O28).
- Separation of the two stores now rests on the permission mapping at the home service and on who holds `roles.manage` at the node, instead of on separate account stores.
- Hosted demos lose the `ops-<cc>` names; DNS wildcard records are unaffected.
