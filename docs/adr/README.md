# Architecture Decision Records

Date: 14 December 2026. All records are drafts for approval unless marked otherwise.

| ADR | Title | Status |
|---|---|---|
| [ADR-000](ADR-000-aman-reuse-extraction-and-reference-boundary.md) | AMAN reuse, extraction and reference boundary | Proposed |
| [ADR-001](ADR-001-modular-monolith-for-initial-release.md) | Modular monolith for initial release | Proposed |
| [ADR-002](ADR-002-federated-national-data-sovereignty.md) | Federated national data sovereignty (Platform Hub and National Nodes) | Accepted in part: Hub vault, per-application push, no cross-country sync |
| [ADR-003](ADR-003-country-scoped-authorisation-and-data-access.md) | Country-scoped authorisation and data access | Proposed |
| [ADR-004](ADR-004-traveller-identity-and-pseudonymous-vnti-id.md) | Traveller identity and pseudonymous VNTI ID | Proposed |
| [ADR-005](ADR-005-evidence-provenance-and-immutable-history.md) | Evidence provenance and immutable history | Proposed |
| [ADR-006](ADR-006-destination-on-demand-applications-and-independent-payments.md) | Destination-on-demand applications and independent payments | Proposed |
| [ADR-007](ADR-007-workflow-definition-and-execution-model.md) | Workflow definition and execution model | Proposed |
| [ADR-008](ADR-008-policy-versioning-and-explainable-assessment.md) | Policy versioning and explainable assessment | Proposed |
| [ADR-009](ADR-009-digital-credential-format-and-trust-model.md) | Digital credential format and trust model | Decided by ADR-026 |
| [ADR-010](ADR-010-nhibernate-mapping-conventions.md) | NHibernate mapping and schema migration conventions | Accepted by Ahmad (convention automapping on an explicit entity list) |
| [ADR-011](ADR-011-kafka-event-envelope-and-idempotency.md) | Kafka event envelope and idempotency | Proposed |
| [ADR-012](ADR-012-api-pnr-versus-actual-border-movement-model.md) | API/PNR versus actual border movement model | Proposed |
| [ADR-013](ADR-013-financial-document-processing-and-data-minimisation.md) | Financial document processing and data minimisation | Proposed |
| [ADR-014](ADR-014-audit-retention-and-data-subject-rights.md) | Audit, retention and data-subject rights | Proposed |
| [ADR-015](ADR-015-deployment-options-dedicated-national-instance-versus-shared-tenant.md) | Deployment options: dedicated national instance versus isolated shared tenant | Proposed |
| [ADR-016](ADR-016-vnti-aman-repository-and-runtime-separation.md) | VNTI/AMAN repository and runtime separation | Proposed |
| [ADR-017](ADR-017-claude-code-cloud-development-environment-and-repository-permissions.md) | Claude Code cloud development environment and repository permissions | Proposed |
| [ADR-018](ADR-018-workflow-engine-reuse-adaptation-decision.md) | Workflow engine reuse/adaptation decision | Proposed |
| [ADR-019](ADR-019-risk-matrix-reuse-adaptation-decision.md) | Risk matrix reuse/adaptation decision | Proposed |
| [ADR-020](ADR-020-authentication-and-authorisation-reuse-adaptation-decision.md) | Authentication and authorisation reuse/adaptation decision | Accepted by Ahmad: adapted AMAN login, per-deployment RS256, MFA deferred; machine clients added (v1.3) |
| [ADR-021](ADR-021-multi-destination-submission.md) | Multi-destination submission | Accepted by Ahmad (SRS v1.2) |
| [ADR-022](ADR-022-hub-face-deduplication-gallery.md) | Hub face deduplication gallery | Superseded by ADR-030 and ADR-031 |
| [ADR-023](ADR-023-federation-envelope-v1-and-trust-entries.md) | Federation envelope v1 and trust entries | Proposed (M0b-1 spike) |
| [ADR-024](ADR-024-aman-solution-layout-and-naming.md) | AMAN solution layout and naming | Accepted by Ahmad |
| [ADR-025](ADR-025-pilot-messaging-without-kafka-and-redis.md) | Pilot messaging without Kafka and Redis | Accepted for the P0 pilot |
| [ADR-026](ADR-026-wallet-issuance-and-mobile-app.md) | Wallet issuance profile and mobile app framework | Accepted as assumption (A13) |
| [ADR-027](ADR-027-haip-alignment-and-android-traveller-app.md) | HAIP alignment and the Android traveller app | Accepted for implementation (mobile round, 15 December 2026) |
| [ADR-028](ADR-028-abtc-feature-alignment.md) | APEC Business Travel Card feature alignment | Accepted for implementation (SRS v1.4); home attestation decided by Ahmad, other choices are assumptions A46 to A53 |
| [ADR-029](ADR-029-aman-design-system-test-users-and-demo-data.md) | AMAN design system, sign-in test users and demo data | Accepted for implementation (requested by Ahmad; gating choices are assumptions A54 to A57) |
| [ADR-030](ADR-030-home-country-kyc-and-no-hub-face-gallery.md) | Home-country KYC and no face gallery | Partly superseded by ADR-031; destination identity check (decision 5) not built |
| [ADR-031](ADR-031-node-to-node-without-hub.md) | Node-to-node without a central Hub | Accepted for implementation (Ahmad, 15 December 2026); directory and app choices are assumptions A58 to A63 |
| [ADR-032](ADR-032-operator-fee-country-integrations-and-member-lists.md) | Operator fee, per-country integrations and member lists kept by each country | Accepted for implementation (Ahmad, 15 December 2026); details are assumptions A64 to A71 |
| [ADR-033](ADR-033-market-entry-changes-africa-caribbean.md) | Market entry changes (ID card, national ETA link, legal-basis gate, lane enrolment, lane recognition) and Caribbean demo countries | Accepted for implementation (Ahmad, 15 December 2026); details are assumptions A72 to A80 |
| [ADR-034](ADR-034-first-time-visitors-destination-identity-check.md) | First-time visitors from non-member countries, verified by the destination as a workflow step | Accepted for implementation (Ahmad, 15 December 2026); amends ADR-030 decision 4; details are assumptions A81 to A87 |
| [ADR-035](ADR-035-card-issuance-wallet-and-physical-card.md) | Card issuance as a workflow step: wallet card and physical card (mocked print bureau) | Accepted for implementation (Ahmad, 15 December 2026); amends ADR-028 / A46; details are assumptions A88 to A95 |
| [ADR-036](ADR-036-hosted-demo-on-one-vps.md) | Hosted demo on one VPS (Hostinger) behind a TLS reverse proxy | Accepted for implementation (Ahmad, 15 December 2026, demo only); details are assumptions A96 to A100 |
| [ADR-037](ADR-037-home-country-visibility-of-applications.md) | Home-country visibility of applications: consent statement and sealed destination answers per home country | Accepted (Ahmad chose the per-country option, 15 December 2026); built |
| [ADR-038](ADR-038-workflow-authoring-and-modern-ui.md) | Workflow authoring aligned with AMAN (canvas designer, conditions, outcomes, HTTP and notification steps, reusable blocks, dry run, runs) and a modern UI | Accepted for implementation (Ahmad, 15 December 2026); D1 to D5 are assumptions A105 to A112; built |
| [ADR-039](ADR-039-access-control-integration-clients-and-country-settings.md) | Editable roles, per-user exceptions, integration clients with IP allowlists, versioned country settings | Accepted for implementation (Ahmad, 15 December 2026); details are assumptions A113 to A120; built |
| [ADR-040](ADR-040-service-content-fees-attachments-and-entries.md) | Service content (rich text, any number of languages, amended), fee breakdown, documents uploaded with the application, entry limits | Accepted for implementation (Ahmad, 15 December 2026; chose upload with the application; rich text and more languages 16:52 UTC); details are assumptions A121 to A130; built |
| [ADR-041](ADR-041-trips-and-pre-travel-check.md) | My trips: declared trips, the pre-travel check and the consultIssuer workflow activity | Accepted for implementation (Ahmad, 15 December 2026, 16:59 and 17:02 UTC); details are assumptions A131 to A137, open item O15; built |
| [ADR-042](ADR-042-choice-questions-lookups-and-country-seed-packs.md) | Choice questions with lookups, templates in any language, country seed packs modelled on public entry rules, and the ADR-040/041 leftovers (app parity, pinned roots, scanning hook, trip dry run and reminder, paging, mobile CI) | Accepted for implementation (Ahmad, 15 December 2026, 17:39 UTC); details are assumptions A138 to A147; built |
| [ADR-043](ADR-043-optional-redis-cache-and-kafka-transport.md) | Optional Redis cache (FusionCache L1, Redis L2 and backplane) and Kafka transport for local outbox messages (MassTransit 8 rider), each behind a configuration switch; demo off, production on | Accepted (Ahmad, 16 December 2026, 05:02 UTC; MassTransit 8 chosen 05:10 UTC); details are assumptions A148 to A153; built |
| [ADR-044](ADR-044-aman-solution-layout-main-integration-business.md) | AMAN solution layout: Vnti.Api.Main (people) and Vnti.Api.Integration (the only door to other countries and outside systems) per deployment, one gRPC Business host per country named after it, Contracts, Admin, Simulation, Web, K8s | Accepted (Ahmad, 16 December 2026, 05:13 to 05:26 UTC, decision card 05:22 UTC); details are assumptions A154 to A160, open item O18; built |
| [ADR-045](ADR-045-aman-parity-helm-search-workflow-controllers.md) | AMAN parity: Argo CD and Helm charts for VNTI and its infrastructure (PostgreSQL, Redis, Kafka, kafka-ui, OpenSearch, RustFS) with local, pilot and Azure values; OpenSearch sync per country; workflow library, packages, return to step and terminate; AMAN folders; MVC controllers in areas | Accepted for implementation (Ahmad, 16 December 2026, 06:41 to 06:49 UTC); details are assumptions A161 to A170, open items O19 to O21; built |
| [ADR-046](ADR-046-portal-design-and-small-screens.md) | Portal and console design aligned with AMAN, one shared table, filter card and form dialog, and layouts for phones and tablets | Accepted for implementation (Ahmad, 16 December 2026); amends ADR-038 and ADR-029; built |
| [ADR-047](ADR-047-country-grants-totp-and-ip-allowlist.md) | Countries grant each other access: client ID, secret and TOTP, permissions per message type, IP allowlist checked on every message | Accepted for implementation (Ahmad, 16 December 2026); amends ADR-039 decision 3 and ADR-023; details are assumptions A171 to A180 |
| [ADR-048](ADR-048-navy-panel-design-for-all-portals.md) | Navy panel design for the public and inner pages of all portals, destination map, country names and plural forms | Accepted for implementation (Ahmad, 16 December 2026); amends ADR-046; built |
| [ADR-049](ADR-049-home-first-approval-single-payment-and-card-after-all-decisions.md) | Home country approves first (or a primary country for citizens of non-members), merged documents, single or per-country payment, risk matrix like AMAN, workflow per nationality, internal and external status, card after every country decides | Accepted for implementation (Ahmad, 17 December 2026, 08:39 UTC; decision card 08:43 UTC); supersedes ADR-028 decision 2 for the order; details are assumptions A181 to A190, open items O24 and O25; built |
