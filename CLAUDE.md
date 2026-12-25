# VNTI – Claude Code Development Instructions

## 1. Source of Truth

- `docs/VNTI-SRS-001.md` is the primary functional and technical requirements baseline.
- Read the relevant requirements before designing or implementing any feature.
- Do not silently change approved requirements.
- Record material architectural decisions as Architecture Decision Records (ADRs).
- When requirements conflict or are ambiguous, identify the conflict and request clarification rather than inventing business rules.

## 2. AMAN Reference Platform

AMAN is an existing, separate platform and must be treated as a reference implementation.

- Inspect AMAN before implementing equivalent functionality.
- Treat AMAN source code as read-only.
- Never modify AMAN as part of VNTI development.
- Do not copy AMAN wholesale.
- Reuse only components that are technically suitable, sufficiently decoupled and legally permitted.
- Document every significant reuse decision, including its source, dependencies, limitations and required modifications.
- Do not introduce AMAN-specific business concepts into VNTI's domain model.
- Do not make VNTI dependent on AMAN being deployed or running.

## 3. Engineering Principles

- Prefer a modular monolith initially.
- Use Clean Architecture and Service Architecture.
- Avoid unnecessary microservices and distributed complexity.
- Do not use CQRS or mediator patterns.
- Use .NET 10 and C# 14.
- Use PostgreSQL with NHibernate and the established mapping conventions.
- Do not introduce Entity Framework Core.
- Keep domain models focused on state, properties and construction.
- Place business rules in appropriate application/domain services.
- Use design patterns only when they solve a demonstrated problem.
- Review concurrency, performance, transaction boundaries, N+1 queries and failure handling.

## 4. Security and Sovereignty

- Enforce country-level data isolation and purpose-specific access.
- Never create unrestricted cross-country access to passenger records.
- Do not expose raw biometric templates to destination countries by default. The passport photo, the live photo of the identity check and the selfie of a trip are sent as photos, with the traveller's consent (ADR-076, Ahmad 23 December 2026). Financial documents are sent as files to a destination whose service takes financial evidence, unless the hosting country withholds that type for that destination (ADR-063, Ahmad 18 December 2026; replaces the earlier figures-only rule of ADR-013).
- The picture of the page of a passport without a chip stays with the country that holds the profile: its officers see it, destinations never receive it (ADR-079, Ahmad 25 December 2026).
- Preserve auditability, data provenance and decision explainability.
- Never use production secrets, real traveller information or live biometric data in development.
- Use synthetic data and mocked integrations.
- Never connect development environments to AMAN production infrastructure or live government systems without explicit approval.

## 5. Workflow and Risk Assessment

- Assess AMAN's existing dynamic workflow engine before considering a new implementation.
- Assess AMAN's risk matrix and policy capabilities before creating alternatives.
- Keep evidence confidence, assessment findings and policy outcomes distinguishable.
- Do not create a universal traveller safety score.
- Ensure destination-country decisions remain independent and explainable.
- Preserve workflow versions, execution history, human review and audit records.

## 6. Development Discipline

- Do not implement large features before documenting their design and boundaries.
- Work in small, reviewable increments.
- Build tests alongside implementation.
- Do not introduce dependencies without justification.
- Keep API contracts, database migrations and integration boundaries documented.
- Update technical documentation when implementation decisions change.
- Make every change to the traveller portal in the mobile app too, in the same pull request, with the same fields, checks and texts, or state in the pull request why not (ADR-079, Ahmad 25 December 2026).
- Report assumptions, risks, limitations and unresolved questions explicitly.

## 7. Approval Boundary

During the initial assessment phase, do not generate the production application structure or implement application functionality.

First deliver the AMAN assessment, capability reuse matrix, proposed VNTI architecture, repository structure, ADRs and phased implementation plan for review.

Implementation begins only after the user approves the proposed baseline.