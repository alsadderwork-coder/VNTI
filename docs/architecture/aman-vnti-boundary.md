# AMAN and VNTI Boundary

Document: VNTI Milestone 0
Date: 14 December 2026
Status: Draft for approval
Related: ADR-000, ADR-016, `docs/aman-reference/aman-capability-matrix.md`

## 1. Rules

| # | Rule | Enforcement |
|---|---|---|
| B1 | VNTI has its own repository, solution, databases, Kafka cluster or topics namespace, Redis, object storage buckets, IdP realms, secrets, Helm releases, Kubernetes namespaces and pipelines | Repository and infrastructure review at Milestone 0b |
| B2 | No VNTI project references an AMAN project, assembly, NuGet package or Git submodule | Architecture test: assembly references must not match `Aman.*`; CI fails on any `Aman.` package or project reference |
| B3 | VNTI never calls an AMAN API, database, broker or cache at run time, in any environment | No AMAN hostnames in VNTI configuration; network policies in VNTI namespaces deny egress to AMAN namespaces |
| B4 | AMAN source is read-only for VNTI work. No commit, push, branch or file change in AMAN | Conduct rule: read commands only on the AMAN folder, which stays writable by Ahmad's decision (14 December 2026); AMAN is not attached to the VNTI cloud session as a repository |
| B5 | Code adapted from AMAN is re-implemented in VNTI namespaces, or copied only after the capability matrix is approved and IP ownership is confirmed | Each copied file carries a provenance header: AMAN path, AMAN commit, date, reason, changes. Recorded in `docs/aman-reference/reuse-register.md` (created at first copy) |
| B6 | AMAN domain concepts do not enter VNTI domain models: port, terminal, gate, desk, shift, zone, eGate, station, transaction, conveyance, GOD, SEND_TO_SECURITY | Architecture test on VNTI domain type and member names against a denylist; code review |
| B7 | VNTI does not reuse AMAN configuration files, seeds, test data, keys, certificates or secrets | Secret scanning in VNTI CI; no AMAN files copied into `deploy/` |
| B8 | A future shared package is created only when a boundary is stable, both products benefit, and the change is approved as a separate AMAN change with its own impact assessment | ADR required; none proposed for the pilot |
| B9 | AMAN may later integrate with VNTI only as an external consumer (for example a border system calling the VNTI credential verification API), through the same published, versioned contract as any other border system | Contract tests; no privileged path |

## 2. Dependency direction

```text
VNTI domain and application modules
        |
        v
VNTI-owned interfaces (Vnti.Application contracts, Vnti.Integrations.Contracts)
        |
        v
VNTI infrastructure and adapters (NHibernate, Kafka, Redis, object storage, providers, simulators)

AMAN  --(design reference only, no build or run-time edge)-->  VNTI source
```

## 3. What VNTI takes from AMAN

Only what `aman-capability-matrix.md` classifies as Adapt: conventions and patterns (service classes, `Result<T>`, permission attribute shape, outbox, cache conventions, NHibernate JSON components and listeners, Helm and pipeline layout), the workflow definition model and condition operators, and the UI design system and designer UX.

## 4. Known AMAN issues that VNTI must not inherit

Listed in the AMAN assessment, kept outside this public repository. VNTI controls that prevent them: no secrets in configuration files (secret scanning in CI), authenticated encryption with keys from a key manager, no anonymous endpoints (endpoint guard coverage test), server-derived roles, versioned SQL migrations instead of runtime schema generation, country isolation by construction, durable idempotency, strict TLS validation.
