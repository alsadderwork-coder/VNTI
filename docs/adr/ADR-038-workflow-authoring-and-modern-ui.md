# ADR-038: Workflow authoring aligned with AMAN, and a modern UI

Status: Accepted for implementation (15 December 2026). Scope requested by Ahmad ("make it a more latest modern UI, attractive with animations", 15:04 UTC; "All, following aman workflow design", 15:05 UTC). Decisions D1 to D5 below were put to him at 14:23 UTC without an answer. They are taken as the recommended answers under his standing 30-minute rule and can be overturned (hand-over A105 to A112).
Amended by: ADR-046 (modern UI: flat look, small-screen layouts)
Date: 15 December 2026

## Context

The workflow runtime in VNTI is complete. It has persisted instances with optimistic concurrency, parallel branches, timers, waits, human tasks and two-person publication (ADR-007, ADR-018, ADR-024). Authoring is the weak part: the editor is an SVG diagram with a form beside it, inside the Products page, and steps are often edited as JSON.

AMAN's Flow area has these pieces, and VNTI has none of them yet:

- a workflows list and a versions page;
- a full-height designer with a canvas;
- a step picker;
- a configuration panel for each step;
- a condition builder;
- reusable blocks;
- HTTP and notification steps;
- test runs, a runs list and a run viewer.

The gap analysis is in the master documents (`aman-reference/vnti-aman-alignment-plan.md`). It is kept out of the public repository because it describes AMAN.

## Decisions

### Workflow model

- **D1. The workflow stays inside the product version.**
  - One document per product version covers fees, questions, policy rules and the workflow.
  - That document is pinned to each application (ADR-007) and approved by two people.
  - The designer gets its own route (`/workflows/{productVersionId}`) and saves only the workflow part of the definition.
- **D2. Reusable blocks are allowed.** Each block is country-scoped, versioned and approved by two people. When a product version is submitted, every block it uses is resolved and copied into it. A running case never resolves a block by reference. Building blocks is a later slice of this ADR.
- **D3. Activities are defined in code.**
  - The node publishes a catalogue of step types and activities: names in English and Arabic, icon, category, possible results, and whether the step waits.
  - The designer builds its picker and panels from that catalogue, and an architecture test keeps the catalogue complete.
  - Following AMAN, the designer will also offer HTTP and notification steps, in a later slice. An HTTP step names a host on the country's approved list and a stored secret by its name. URLs and credentials are never typed into the workflow. This matches the recommended option on Ahmad's 15:06 card. If he picks "Free HTTP step", this ADR is amended.
- **D4. The canvas uses @xyflow/svelte 2.1.0 (MIT).** It is the library AMAN uses, AMAN at 1.5.0. The canvas is always laid out left to right; the panels around it follow the reading direction.
- **D5. A test run is a dry run.** It runs in memory against one of the country's synthetic simulation cases. Policy rules and conditions are evaluated for real; activities, HTTP steps, the officer's decision and timeouts return what the author chooses in the test-run form. Nothing is written, no provider or connection is called and no message leaves the node. Only the audit entry is stored. (As built: the first draft of this ADR said a rolled-back transaction against simulators; in-memory was chosen because a rollback cannot undo calls to simulators or to other nodes.)

### Modern UI

- **UI kit.** `@vnti/ui` gains components on bits-ui 2 (MIT), which is the base of the shadcn-svelte components AMAN uses:
  - dialog, tooltip, tabs and a command menu (sheet, dropdown menu and popover were not needed);
  - toasts through svelte-sonner (MIT);
  - a page header, a status pill, a code chip and an empty state.
- **Theme.**
  - The AMAN palette of ADR-029 stays the base, with a deeper navy brand, gradient accents, softer shadows and larger radii.
  - Dark mode is added with its own tokens. The choice is stored in a cookie so the server renders the right theme without a flash.
- **Motion.**
  - Page changes use the browser's View Transitions API through SvelteKit's `onNavigate`. Browsers without it simply change pages without animation.
  - Cards, lists and panels enter with short CSS animations (150 to 300 ms), and buttons and cards respond to hover and press.
  - Everything is turned off under `prefers-reduced-motion`.
  - No animation library is added.
- **Shell.**
  - The sidebar collapses to an icon rail, and the choice is remembered.
  - The header shows breadcrumbs and a theme switch.
  - A command menu (Ctrl+K or Cmd+K) jumps to pages.
  - The designer page collapses the sidebar, as AMAN's designer does.
  - Everything remains right-to-left safe (logical properties only).

### Rules VNTI keeps regardless of the reference

- No URL or credential is typed into a workflow; HTTP steps use named connections.
- Running instances are persisted in the node's database.
- Every workflow endpoint requires a signed-in caller with the right permission.
- No backward GoTo cycles.
- Publication needs two people.
- All designer text is translated; run history shows names, not raw identifiers.
- Border-session concepts (station type, direction, transaction status) stay out of VNTI's domain.

## Slices (built in this order, delivered in one pull request at Ahmad's request, 15:09 UTC)

1. ADR, UI kit, theme and motion, shell, the step catalogue endpoint, the workflows list, and the canvas designer with step picker, step panels, validation panel and JSON and settings tabs.
2. Typed condition tree and condition builder; outcomes allowed per human task. Plan items C5, U5, C6, U6.
3. HTTP and notification steps over named integrations (D3), and integration clients (Ahmad, 15:07 UTC: "integration client with ip white listing"). An integration client is an external system that calls the node. It has an id and a secret, stored hashed and shown once; scopes; and an allowed list of IP addresses and CIDR ranges. Calls from any other address are refused and audited. Clients are enabled, disabled and have their secret rotated under dual control.
4. Reusable blocks (D2). Plan items C7, U7.
5. Dry run and the test-run tab, the runs list and the run viewer. Plan items C8, U8, C9, U9.
6. Paged list pages with filters across the portal. Plan items C2, U2.

## As built (15 December 2026, one pull request)

- Slices 1 to 5 are built: canvas designer at `/workflows/{productVersionId}` (palette, step picker, step panels, live validation, Designer, Test run and JSON tabs), typed condition builder, branch cases, officer outcomes per human task with optional conditions and a due time, HTTP and notification steps, reusable blocks at `/workflows/blocks`, dry run, the runs list at `/workflows/runs` with filters and paging, and the run viewer.
- Submitting a product version now requires a change note (3 to 1000 characters), shown to the approver.
- The case page shows the outcomes the workflow allows and the review due time, and hides the forms it does not allow; the node refuses a disallowed outcome in any case.
- Slice 6 is partial: only the runs list is paged. The applications queue and other lists keep their current form.
- The Products page keeps the old SVG designer for fees, questions and rules; a draft there has a link to the new designer.
- Both portals have the new shell, a theme switch, view transitions and toasts, and show the country's branding (ADR-039).

## Consequences

- New front-end dependencies: bits-ui, svelte-sonner and @xyflow/svelte, all MIT. The SBOM and vulnerability-scan job covers them.
- The old SVG designer is removed once the canvas designer reaches parity. The Products page keeps fees, questions and rules as JSON until a later questions and rules editor.
- The ops console (Blazor) keeps its stack and only takes the colour tokens.
