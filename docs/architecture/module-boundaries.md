# VNTI Module Boundaries

Document: VNTI Milestone 0
Date: 14 December 2026
Status: Draft for approval
Related: `solution-architecture.md`, ADR-001, ADR-003

## 1. Rules for every module

1. A module owns its tables. No other module reads or writes them directly; access is through the owning module's application service interface (in-process) or its events.
2. Modules communicate in-process through VNTI-owned C# interfaces in `Vnti.Application/{Module}/I*Service`; no mediator, no in-process message bus.
3. Asynchronous reactions use domain events written to the outbox in the same transaction, published to Kafka by the relay.
4. Domain types are plain classes with properties and factories (user standard); business rules live in application or domain services.
5. Every module that stores country-owned data receives the `CountryContext` and stores `country_code`.
6. Dependencies point inwards: Api/Workers to Application to Domain; Infrastructure and Integrations implement Application interfaces. Domain references nothing.
7. Cycles between modules are not allowed; tested by architecture tests.

## 2. Modules

| # | Module | Location | Responsibilities | Owned data (main entities, SRS 10.1) | May call | Publishes (examples) |
|---|---|---|---|---|---|---|
| 1 | Identity & Access | Hub, Node | Principal resolution from the deployment's own token service claims, country membership, permission catalogue, ABAC guards, service identities | `CountryUser` (government account, owned by the node), `Role`, `Permission`, grant tables | Audit | `Principal.AccessDenied` (audit only) |
| 2 | Traveller Profile | Hub | Account, profile, names and scripts, contacts, documents, profile status, correction requests, identity links and merge/split with dual control, per-destination subject id mapping, duplicate-profile check through the deduplication adapter (SRS v1.2) | `Traveller`, `TravellerAccount`, `TravellerContact`, `TravellerIdentity`, `TravelDocument`, `IdentityLink` | Evidence, Consent, Audit | `Traveller.ProfileStatusChanged`, `TravelDocument.Superseded` |
| 3 | Identity Verification | Hub (profile level), Node (destination-required) | Verification sessions, provider orchestration, manual government verification records | `VerificationSession`, `VerificationEvidence` | Evidence, Integrations | `Verification.Completed` |
| 4 | Biometric Assurance | Hub / Node | Provider-agnostic verification; liveness separate from match; references only | `BiometricAttestation` | Evidence, Integrations | `Biometric.AttestationRecorded` |
| 5 | KYC Hub | Hub / Node | Adapter selection by country, product, category, step | `KycCheck` | Evidence, Integrations | `Kyc.CheckCompleted` |
| 6 | Evidence & Document Management | Hub (Vault), Node (case copies) | Immutable evidence records, assertions, provenance, validity, supersession, artefact storage, reusability evaluation | `EvidenceArtifact`, `EvidenceAssertion`, `EvidenceSource` | Consent, Object storage | `Evidence.Recorded`, `Evidence.Revoked` |
| 7 | Consent & Privacy | Hub | Consent records, purpose catalogue, data-subject requests, retention restriction | `ConsentRecord`, `DataSubjectRequest` | Audit | `Consent.Withdrawn` |
| 8 | Destination Catalogue | Node (authoring), Hub (mirror) | Products, eligibility, schema versions, fee schedules, availability state, evidence acceptance rules | `DestinationCountry`, `DestinationApplicationProduct`, `ApplicationSchemaVersion` | Payments (fee schedule), Policy | `Catalogue.ProductPublished` |
| 9 | Application Management | Hub (draft, traveller view), Node (case) | Draft, submission package, case lifecycle, snapshots, RFIs, timeline, withdrawal, reconsideration | `DestinationApplication`, `ApplicationEvidence`, `ApplicationStatusHistory`, `ApplicationTask`, `ApplicationDecision` | Workflow, Policy, Payments, Credential, Federation | `Application.Submitted`, `Application.StatusChanged`, `Application.Decided` |
| 10 | Payment & Settlement | Node | Payment orders from server-side fees, provider checkout, webhooks, ledger, refunds, reconciliation, settlement export | `FeeSchedule`, `PaymentOrder`, `PaymentTransaction`, `Refund`, `SettlementBatch`, payment ledger | Integrations, Application | `Payment.Captured`, `Payment.Refunded` |
| 11 | Workflow Engine | Node | Definitions, versions, instances, tokens, tasks, timers, waits, execution history | `WorkflowDefinition`, `WorkflowDefinitionVersion`, `WorkflowInstance`, `WorkflowExecution`, `WorkflowTask` | Application (operations), Policy | `Workflow.TaskCreated`, `Workflow.Completed` |
| 12 | Policy & Assessment | Node | Policy versions, rules per dimension, evaluation, findings, simulation | `DestinationPolicy`, `DestinationPolicyVersion`, `Assessment`, `AssessmentFinding` | Evidence (case copy), Screening, Financial | `Assessment.Completed` |
| 13 | Security & Intelligence | Node | Screening adapters, match states, officer resolution | `ScreeningMatch` | Integrations | `Screening.MatchRaised` |
| 14 | Financial Document Intelligence | Node (worker) | Classification, extraction with confidence and provenance, arithmetic validation, authenticity indicators, minimised assertions | `FinancialAnalysis`, `FinancialTransactionExtract` | Integrations, Evidence | `Financial.AnalysisCompleted` |
| 15 | Credential & Authorisation | Node (issuer), Hub (wallet index) | Authorisations bound to one travel document, credential signing, status events, verification API, carrier boarding check, suspension, revocation, annulment and re-link with dual control (SRS v1.2) | `DestinationAuthorisation`, `Credential`, `CredentialStatusEvent`, `SigningKeyReference` | Key management, Audit | `Authorisation.Issued`, `Credential.StatusChanged` |
| 16 | Federation | Gateway, Hub, Node | Agreements, requests, responses, attestations, trust registry (issuers, CSCA trust store with CRLs, verifier registry with claim sets, carrier registry; SRS v1.2), replay protection. Entries about a country are signed by that country's own root key; the Hub only publishes (ADR-002) | `FederationAgreement`, `FederationRequest`, `FederationResponse`, `TrustedIssuer` | Audit, Key management | `Federation.RequestReceived` |
| 17 | Movement & API/PNR | Node (Phase 3) | Expected movement, airline events, actual border movement, kept separate | `ExpectedMovement`, `AirlineOperationalEvent`, `ActualBorderMovement` | Integrations | `Movement.Recorded` |
| 18 | Immigration Compliance | Node (Phase 3) | Reconciliation, discrepancies, stay calculation, findings, attestations with coverage | `MovementDiscrepancy`, `StayCalculation`, `ComplianceFinding`, `TravelComplianceAttestation` | Movement, Federation | `Compliance.FindingConfirmed` |
| 19 | Notification | Hub, Node | Templates by country, language, channel, version; delivery; no sensitive content in insecure channels | `Notification`, templates | Integrations | `Notification.Sent` |
| 20 | Audit & Governance | All | Hash-chained append-only audit, retention policies, audit queries under mandate | `AuditEvent`, retention policies | none (sink) | none |
| 21 | Country Administration | Node | Users and roles (node token service accounts), products, fees, workflows, policies, integrations, templates, retention, agreements; dual-control publication | configuration tables per module (owned by those modules; admin is a UI and orchestration module) | Owning modules | none |
| 22 | Platform Operations & Reporting | Hub, ops console | Instance and integration health, onboarding status, key and trust status, aggregated metrics only where approved | platform tables, no case data | Audit | none |

## 3. Dependency rules (enforced by architecture tests)

- `Vnti.Domain` references no other VNTI project and no infrastructure package (NHibernate, Kafka, ASP.NET Core).
- `Vnti.Application` references `Vnti.Domain` only.
- `Vnti.Infrastructure` and `Vnti.Integrations` reference `Vnti.Application` and `Vnti.Domain`, never Api or Worker hosts.
- Hosts reference Application, Infrastructure, Integrations.
- Namespace rule: `Vnti.Application.{ModuleA}` may reference `Vnti.Application.{ModuleB}` only through `I*Service` interfaces and public DTOs, never repositories or entities of module B.
- No type, member or table name from the AMAN denylist (see `aman-vnti-boundary.md` B6).
- No reference to `Aman.*`, `MediatR`, `Microsoft.EntityFrameworkCore`, `MassTransit` assemblies anywhere.

Implementation note: these rules can be expressed with reflection-based xUnit tests without a new library. An architecture-testing library (for example ArchUnitNET or NetArchTest) is optional and would need its own justification.

## 4. Module ownership of application state

`DestinationApplication.status` changes only through `IApplicationCaseService` operations (`Submit`, `MarkValidated`, `RequestInformation`, `RecordApplicantResponse`, `Escalate`, `RecordDecision`, `Withdraw`, `Cancel`, `Close`, `Reconsider`). The workflow engine invokes these operations; it never writes application tables. Each operation validates the transition table, checks permission and country, writes status history and audit in one transaction, and returns 409 semantics on invalid transitions (SRS 11.8).
