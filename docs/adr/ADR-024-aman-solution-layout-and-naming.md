# ADR-024: AMAN solution layout and naming

Status: Accepted by Ahmad (14 December 2026, decision card). Project list amended by ADR-044 (same solution structure as AMAN).
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

The M0b-1 skeleton followed the structure suggested in SRS 9.4 (`src/Vnti.Domain`, `Vnti.Application`, `Vnti.Infrastructure`, `src/hosts`). The engineering team works daily in AMAN's layout, and restructuring gets more expensive with every module.

## Decision

Use AMAN's layout and naming:

```text
Platform/
  Backplane/  Vnti.Core (Domain/ entities, Services/ contracts and pure rules), Vnti.Infra (Svc* implementations, NHibernate, migrations),
              Vnti.Di (composition root), Vnti.Api.Common (shared API plumbing), Vnti.Api.Home, Vnti.Api.Node (hosts), Vnti.Api.Workflow (workflow endpoints, loaded by the node host),
              Vnti.Federation (protocol library), Vnti.Migrator, Vnti.UnitTests
  Frontplane/ web portals
  Cloud/      local stack and deployment
  Tests/      Vnti.ArchitectureTests, Vnti.IntegrationTests
```

Services are named `Svc*` with interfaces `ISvc*`. Hosts stay split by deployment (hub, country node), not by function, because each country runs its own node (ADR-002). This is a recorded deviation from SRS 9.4.

## Consequences

Clean Architecture rules still hold and are tested: `Vnti.Core` references nothing; `Vnti.Infra` references only `Vnti.Core` and no web framework; shared API plumbing never references a host. Domain entities and service contracts share one assembly, as in AMAN, so the rule "module A uses module B only through `ISvc*` contracts" is enforced by review and namespaces rather than by assembly boundaries.

## Alternatives considered

Keep the SRS 9.4 layout: no rework, unfamiliar to the team. AMAN naming with `src/` folders: halfway option, rejected.

## Amendment (15 December 2026)

After ADR-031 the Hub host became the traveller home service of each member country; the code now says so (`Vnti.Api.Home`, `Vnti.Infra/Services/Home`, `Migrations/Home`, `StoreKind.Home`; Node migration 0027 renames `hub_draft_id` and `hub_state_hash`). Ahmad noted that AMAN keeps its workflow in `Aman.Api.Workflow`. VNTI keeps the runtime inside each node process, because a workflow step and the case change it causes commit in one transaction (ADR-007) and hosts stay split by deployment; for the same orientation the workflow endpoints sit in their own project, `Vnti.Api.Workflow`, which the node host maps, and the engine lives in `Vnti.Infra/Services/Workflow`. Ahmad accepted this on 15 December 2026 (12:37 UTC).
