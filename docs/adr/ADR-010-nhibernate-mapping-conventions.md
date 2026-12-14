# ADR-010: NHibernate mapping and schema migration conventions

Status: Accepted by Ahmad (14 December 2026)
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 9.2 specifies "NHibernate with custom automapping/mapping conventions" and requires "explicit mapping conventions and reviewable mapping configuration", and forbids generating mappings "at runtime from arbitrary domain metadata". SRS 17 (Milestone 0 deliverables) requires "No hidden runtime schema generation". AMAN uses convention automapping and runs NHibernate SchemaUpdate at start-up.

## Decision

1. Mapping: AMAN-style convention automapping, applied only to an explicit list of registered entity types, never to whole assemblies. VNTI owns its convention rules (naming, UTC, JSON components, identifiers, version columns, encrypted value types backed by VNTI key management, not AMAN's field encryption). Per-entity overrides are allowed where a convention does not fit.
2. Reviewability: CI exports the generated mappings (hbm XML) per store as a build artefact and fails if they differ from the committed snapshot, so every mapping change is visible in review.
3. Schema changes: no SchemaUpdate or SchemaExport in application hosts. Versioned SQL migrations per store, run by `Vnti.Migrator`; CI validates the generated mappings against the migrated schema. Reason: SRS 17 forbids hidden runtime schema generation, and VNTI's append-only tables, CHECK constraints (`country_code`), revoked UPDATE/DELETE grants and triggers (data-isolation-strategy section 3) cannot be produced by SchemaUpdate.
4. Optimistic concurrency via version columns on mutable aggregates.

## Consequences

Less mapping code than per-entity ClassMapping<T>. The mapping snapshot keeps the generated model reviewable. SRS 18.1 rule 13 was amended in v1.2 to match this ADR.

## Alternatives considered

Explicit ClassMapping<T> per entity (previous proposal): replaced by Ahmad's decision.
