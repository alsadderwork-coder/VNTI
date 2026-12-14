# ADR-013: Financial document processing and data minimisation

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

FR-FIN-001 to 016 require optional, destination-configured financial checks, extraction with confidence and provenance, authenticity separate from OCR confidence, and minimised disclosure.

## Decision

Financial Document Intelligence runs as a node worker behind a provider-neutral contract. Outputs: classification, extracted fields with confidence and provenance, arithmetic validation, authenticity indicators, and destination-specific assertions. Destinations see assertions their policy permits, not raw statements. Raw files stay in the node bucket under retention. Low confidence or suspicion creates a human task.

## Consequences

OCR provider selection deferred to Phase 2.

## Alternatives considered

Hub-level financial analysis reused across destinations: rejected by default (purpose limitation).
