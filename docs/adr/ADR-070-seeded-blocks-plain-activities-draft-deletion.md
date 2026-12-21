# ADR-070: Seeded workflows use reusable blocks; activities without icon or colour; drafts can be deleted

Status: Accepted for implementation (Ahmad, 21 December 2026 05:33 UTC: "why reusable blocks is not being used, it should be used instead of repeating activities, you can also remove the color and icon from the workflow activities, its not that important, also i cannot delete draft workflow, in risk matrix i cannot see the details of the risk matrix its not clickable"). Details are assumptions A337 to A342.
Date: 21 December 2026
Amends: ADR-038 C7 (blocks), ADR-050 (seed parts), ADR-068 (activity catalogue), ADR-069 (seeded risk matrix routing)

## Context

Blocks (ADR-038 C7) existed, but no seed used them: every seeded workflow repeated the same screening, lost or stolen document check, policy check, risk routing and trip re-check steps. Country activities carried an icon and a colour that added nothing to a decision. A draft workflow, block, activity or risk matrix could be edited but never removed.

## Decision

1. Every seed file carries three reusable blocks, seeded and published (dual control: seed submitter and seed approver) as part "blocks", after the risk matrices and before the products:
   - `passport-checks`: watchlist screening, lost or stolen document check, policy check.
   - `risk-by-nationality`: the branch that picks NON-MEMBER, the regional matrix or STANDARD, and the three risk steps (ADR-069).
   - `trip-recheck`: consult issuer, screen again, re-assess (ADR-041); the trip entry is this block step.
   The destination service, its nationality workflows and the home approval place these blocks; officer tasks, auto-grant and the decision branch stay in the workflow itself (blocks may not hold decisions, ADR-038 C7).
2. The home approval now runs the same checks and risk routing as the destination service, which adds the lost or stolen document check there and lets citizens of a regional community get that community's matrix.
3. Country activities have no icon or colour. The fields are no longer validated or shown; values stored in earlier versions are ignored.
4. A draft version of a workflow (service), block, catalogue activity or risk matrix can be deleted by someone with `products.manage`. Submitted and published versions cannot. When the last version of a workflow or block code goes, its library row goes too. Each deletion is audited.
5. On Workflow > Risk matrices the whole card opens the latest version.
6. The Products page is removed (Ahmad, decision card 21 December 2026 06:00 UTC): its version table repeated Workflows. Its three own parts move: "New service" (the guided form) is a button on Workflows; Simulate (synthetic cases against this version and the published one) is in the workflow editor's Test tab beside the dry run; the legal-basis register is shown on Country settings, and Workflows shows a red banner while it blocks publication. `/products` redirects to `/workflows`.

## Consequences

- Node migration 0054 widens the seed history part list with "blocks"; a local stack needs a reset to see the new seeded workflows.
- Expanded step ids carry the block step id as a prefix (`checks:screen`, `trip:issuer`), as for any block.
- New DELETE endpoints: `products/{id}`, `workflow/blocks/{id}`, `workflow/activities/{id}`, `workflow/risk-matrices/{id}`.
