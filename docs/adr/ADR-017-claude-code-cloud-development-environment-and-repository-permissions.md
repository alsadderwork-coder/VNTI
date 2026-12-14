# ADR-017: Claude Code cloud development environment and repository permissions

Status: Proposed
Date: 14 December 2026
Deciders: Ahmad (product owner and architect)

## Context

SRS 18.3 requires VNTI as the only writable repository, AMAN read-only, synthetic data and mocked integrations. Verified state at M0a: no VNTI repository existed. Since 14 December 2026, alsadderwork-coder/vnti (default branch `trunk`) is attached to the project; AMAN is reachable only through a device-folder bridge whose read-only status is not enforced or reported.

## Decision

Use the public VNTI GitHub repository `alsadderwork-coder/VNTI` (public by Ahmad's decision, 14 December 2026; AMAN security findings stay out of it unless he decides otherwise) and attach only it to VNTI threads, with branch protection and pull-request merges by the user. AMAN folder: Ahmad decided on 14 December 2026 that the AMAN folder stays connected as is (not read-only); the rule is that nothing in it is changed. It is enforced by conduct: read commands only, no git commands, no writes, and no copying of source except approved, provenance-tracked reuse (ADR-000). Do not attach AMAN as a repository. No secrets beyond synthetic development values in the cloud environment. Details in docs/development/cloud-environment.md.

## Consequences

AMAN read access stays dependent on the workstation being online.

## Alternatives considered

Upload an AMAN snapshot into the cloud: allowed only as a curated, secret-reviewed subset.
