# ADR-069: Several risk matrices per country, chosen in the workflow

Status: Accepted for implementation (Ahmad, 19 December 2026 18:48 and 18:49 UTC: "should not i have multiple risk matrix and i can use it dynamically in the work flow, for example if nationality x run risk matrix a, if y run b"; "yes and add seed data ... and reflect it to existing workflow"). Details are assumptions A329 to A336.
Date: 19 December 2026
Amends: ADR-049 decision 5 and ADR-055 (one risk matrix per country, in country settings)

## Context

Each country had exactly one risk matrix, kept in its country settings. The `riskAssessment` workflow step took no setting and always ran that matrix. A country could only change scores per nationality inside one matrix (criteria on `applicant.nationality`), with one grid, one set of painted cells and one set of bands for everyone.

## Decision

1. Each country keeps a library of named risk matrices (as AMAN's risk matrices): code, name in each language, description, size, criteria, painted cells and bands. A matrix is versioned: a supervisor drafts and submits it with a change note, and a different supervisor publishes it (dual control, as catalogue activities, ADR-068). A published version never changes.
2. The `riskAssessment` step may name a matrix and, optionally, a version. When a service version is submitted, the matrix's published version is pinned in the step and its content is copied in, as blocks and catalogue activities are (ADR-038 C7, ADR-068). A step that names no matrix runs the country default.
3. The matrix is chosen with ordinary workflow routing: a branch on `applicant.nationality`, `applicant.vettingBasis` or any other fact, a risk step under each case, or a nationality workflow (ADR-049 decision 7) with its own risk step. No new routing mechanism.
4. The matrix in country settings stays as the country default: it runs at intake and in a step that names no matrix. Published workflows keep working unchanged.
5. Each assessment records which matrix and version produced the level (`DEFAULT`, or `CODE v3`). The officer sees it next to the level; the audit trail and the run history keep it. `risk.level`, `risk.likelihood` and `risk.severity` hold the latest assessment of the case; `risk.matrix` names the matrix that produced it.
6. As before, the level is this country's own, never sent to another country or the traveller, and never refuses on its own.

## Consequences

- Node migration 0053 adds `risk_matrix_definition` (published versions immutable by trigger) and `destination_application.risk_matrix`.
- Seed packs carry demo matrices for each country and the seeded workflows choose them: a regional matrix for nationals of the country's real regional community (CARICOM, EAC, ECOWAS, SADC), a stricter matrix for non-member nationals, and a standard matrix for other member nationals. All scores are synthetic.
- Workflow export (format 2) does not carry risk matrices yet: an imported workflow that names one fails submission until the matrix exists on that node (O41).
