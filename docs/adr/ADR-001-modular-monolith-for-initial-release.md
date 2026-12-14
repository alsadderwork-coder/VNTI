# ADR-001: Modular monolith for initial release

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 1 and 9.1 recommend a modular monolith with independently deployable workers where justified, and forbid speculative microservices.

## Decision

One solution and one domain/application/infrastructure code base, organised by module with enforced boundaries (docs/architecture/module-boundaries.md). It is composed into a small number of hosts: Hub API, Hub Workers, Node API, Node Workers, Federation Gateway, Ops Console. Hosts are compositions of the same modules, not separately designed services.

## Consequences

Few deployables, shared code, in-process calls between modules. Module boundaries are protected by architecture tests rather than network boundaries.

## Alternatives considered

Microservice per SRS module (22 services): rejected, operational cost without demonstrated need. Single host for everything: rejected because Pattern A needs country-owned nodes (ADR-002).
