# ADR-005: Evidence provenance and immutable history

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 5.3 and 10.2 require rich evidence metadata, immutability with supersession, and separation of evidence from decisions.

## Decision

EvidenceArtifact (file) and EvidenceAssertion (claim) are insert-only. Corrections insert a new version with supersedes_id. Each record holds source, jurisdiction, method, confidence, quality, validity window, purpose and permitted uses, legal basis or consent reference, integrity hash, classification and retention category. The application role has no UPDATE or DELETE on these tables. Reuse is evaluated per destination acceptance rules at draft time and recorded on the application.

## Consequences

Storage grows with history; queries use current-version views.

## Alternatives considered

Soft delete and in-place update (AMAN pattern): rejected for evidence.
