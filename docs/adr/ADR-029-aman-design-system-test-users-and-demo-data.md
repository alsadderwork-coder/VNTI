# ADR-029: AMAN design system, sign-in test users and demo data

Status: Accepted for implementation (15 December 2026). Requested by Ahmad; the development-only gating is a recommendation taken under his standing instruction and can be overturned (hand-over list A54 to A57).
Note (ADR-033, 15 December 2026): the synthetic demo countries SA and AE named below are now Jamaica (JM) and Trinidad and Tobago (TT) in code, tests and configuration.
Date: 15 December 2026
Deciders: Ahmad ("take the same AMAN design and front-end template and apply it there, also add the test users to the login page, and seed some data like the AMAN code base"); recorded by the implementation thread

## Context

The pilot portals used a plain shadcn-style theme with a top navigation bar. Ahmad asked for the AMAN look and front-end template, test users on the sign-in page, and seeded data as AMAN does for its test ports. AMAN's web front end is a SvelteKit application with shadcn-svelte components, the DM Sans font, a light brand theme, a white sidebar with icon navigation and an active-item indicator, and a sign-in page with a light sky background, a frosted card and a test-user panel shown only when a configuration flag is on. AMAN seeds test transactions with synthetic data from an administration tool.

ADR-024 already adopted AMAN's solution layout and naming. CLAUDE.md section 2 requires that reuse is selective, documented, and brings no AMAN business concepts into VNTI.

## Decision

1. **Design tokens and font (re-implemented, not copied).** `@vnti/ui` `theme.css` takes AMAN's light brand palette as CSS variables (canvas `#f0f0f2`, primary `#2563eb`, destructive `#c8102e`, success, warning and info colours, sidebar tokens, navy brand `#0d2b5e`, sign-in sky `#dbe7ff`) and DM Sans through `@fontsource-variable/dm-sans` (`fonts.css`, self-hosted, no CDN). Icons: `@lucide/svelte`, the Svelte package of the icon set AMAN uses.
2. **Application frame.** New `AppShell` component in `@vnti/ui`: white sidebar with brand, grouped icon links (government portal: Cases and Configuration; traveller portal: one group), active pill with a start-edge bar, user initials and sign-out at the bottom, sticky header for language and actions, mobile drawer. Logical properties keep it right to left. Both portals use it; navigation and role rules are unchanged.
3. **Sign-in page.** New `LoginShell` component: sky gradient, frosted card, product tagline, and an optional "Test users" list. Choosing a user fills the e-mail and password fields; the person still presses Sign in. The operations console (Blazor) lists the platform staff test users in a table on its sign-in page; its styling is otherwise unchanged.
4. **Test users are development-only.** The list is read from a JSON file that `Vnti.DevSetup` writes next to the other local secrets (`test-users-sa.json`, `test-users-ae.json`, `test-users-hub.json`, `test-users-traveller.json`), regenerated on every start from the seeded accounts. A portal shows it only when `VNTI_TEST_USERS_FILE` names the file and, under `NODE_ENV=production`, `VNTI_ALLOW_TEST_USERS=true` is also set; the operations console shows it only in the Development environment with `TestUsers__File` set. The local compose stack sets these; the Helm chart sets none of them. AMAN's way of storing the panel's credentials is not reused: the file holds the synthetic local passwords in clear, because it only exists in the git-ignored local secrets folder.
5. **Demo data through the public APIs.** `DemoSeeder` in `Vnti.Simulators` (off unless `Simulator__Seed__Enabled=true`, which DevSetup sets for the local stack only) creates 12 synthetic travellers `demo01@travellers.vnti.test` to `demo12@...`: register, verify e-mail with the code from the simulator mailbox, profile, passport (`DEMO` numbers, so no simulator trigger fires), identity check, employer for some, submission to SA, AE or both (some priority, some expedited), and payment for all but two. The SA officer then grants three cases and refuses one, leaving the rest in the queue; one traveller's surname shows a possible watchlist match. AE grants automatically under its own rules. Going through the APIs keeps encryption, consent, federation, workflow and audit in force; nothing is written to a database directly. It is idempotent: a traveller whose account already signs in is skipped. `GET /seed` on the simulators shows its status and runs it again.

## Not taken from AMAN

Brand assets, logos and AMAN product names; the animated globe of AMAN's sign-in page; AMAN's border-control domain vocabulary and seed content (ports, transactions, alerts); AMAN's seeding tool and its data generator library. VNTI's people list is a fixed set of 12 invented names.

## Consequences

- Portals look and navigate like AMAN; existing pages keep their content and translations (en and ar).
- A fresh local stack has content in every main screen without manual steps; the seeding takes about four minutes because sign-in endpoints are rate limited and the seeder waits for the window.
- A traveller account left half-created (for example the stack stopped during seeding) is skipped on the next run; reset the stack to seed it again.
- Anyone deploying with the compose file outside a developer machine would show test users; the compose file is development-only (ADR-025, local-stack guide).
