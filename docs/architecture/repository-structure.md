# VNTI Repository Structure

Document: VNTI Milestone 0
Date: 14 December 2026
Status: Approved baseline; M0b skeleton created 14 December 2026. Section 4 lists what exists now.
Related: SRS 9.4, ADR-001, ADR-010, ADR-016, ADR-017

## 1. Repository

- One new repository, `VNTI`, separate from AMAN (SRS 9.1.1 constraint 1).
- Hosting: GitHub public repository (`alsadderwork-coder/VNTI`), because the Claude Code cloud environment works with GitHub repositories (`list_repos` and `add_repo` tooling in this session). Decided by Ahmad (14 December 2026): GitHub (public) during implementation; the project moves to Azure DevOps once implementation is done. CI runs in GitHub Actions in the meantime; build and test steps live in repository scripts so the later Azure DevOps pipeline only adds a pipeline file.
- Default branch `trunk` (verified on the repository), protected; work on `feature/*`, `bugfix/*` (AMAN convention) or the session branch assigned to Claude Code; pull requests with required review and green CI.

## 2. Layout

Current layout (ADR-044, AMAN's solution layout): see section 4. The tree below is the original M0a proposal.

```text
VNTI/
  CLAUDE.md
  README.md
  Vnti.slnx
  Directory.Build.props            # net10.0, LangVersion 14, Nullable enable, TreatWarningsAsErrors true
  Directory.Packages.props         # central package versions
  .editorconfig
  global.json                      # pinned .NET SDK

  src/
    Vnti.Domain/                   # one assembly, folder per module (Travellers, Evidence, Applications,
                                   #   Destinations, Payments, Workflow, Assessments, Authorisations,
                                   #   Credentials, Federation, Movement, Compliance, Audit, Shared)
    Vnti.Application/              # services and interfaces, folder per module
    Vnti.Infrastructure/
      Persistence/                 # NHibernate session factory, explicit mappings, types, listeners
      Migrations/                  # versioned SQL per store: Hub/, Vault/, Node/
      Messaging/                   # outbox, inbox, Kafka publisher/consumer
      Caching/  ObjectStorage/  Cryptography/  Observability/  Security/
    Vnti.Integrations/
      Contracts/                   # provider-neutral interfaces and DTOs
      Simulators/                  # one per category (FR-INT-006)
      Payments/  Kyc/  Biometrics/  DocumentVerification/  SecurityScreening/
      Financial/  ApiPnr/  BorderControl/  Notifications/
    Vnti.Federation/               # protocol, signing, envelope, replay cache (used inside hub and node processes)
    hosts/
      Vnti.Hub.Api/
      Vnti.Hub.Workers/
      Vnti.Node.Api/
      Vnti.Node.Workers/
      Vnti.Federation.Gateway/
      Vnti.Ops.Console/            # Blazor Server
    tools/
      Vnti.Migrator/               # runs migrations for one store per invocation
      Vnti.Seeder/                 # synthetic data only

  web/
    traveller-portal/              # SvelteKit, TypeScript, Tailwind 4, shadcn-svelte
    government-portal/             # SvelteKit; officer workspace + country admin + designers
    packages/ui/                   # shared VNTI design system (shadcn-svelte copy owned by VNTI), i18n

  tests/
    Vnti.UnitTests/
    Vnti.IntegrationTests/         # PostgreSQL via containers, NHibernate mappings, repositories
    Vnti.ArchitectureTests/        # dependency rules, AMAN denylist, endpoint guard coverage
    Vnti.IsolationTests/           # AT-004, AT-005, AT-015 negative tests across two nodes
    Vnti.ContractTests/            # API (OpenAPI), events, federation protocol, adapter contracts
    Vnti.SecurityTests/
    Vnti.EndToEndTests/            # Playwright journeys

  deploy/
    helm/  (charts: hub-api, hub-workers, node-api, node-workers, gateway, ops-console, portals)
    helmfile/  (per environment)
    environments/  (values per environment and per country node; no secrets)
    local/  (docker compose for PostgreSQL, Kafka, Redis, object storage, simulators)
    observability/
  pipelines/  (Azure DevOps YAML, added after the move to Azure; GitHub Actions workflows in .github/workflows until then)

  docs/
    VNTI-SRS-001.md  requirements/  architecture/  adr/  aman-reference/
    api/  events/  federation/  operations/  security/  workflows/  country-onboarding/
    development/cloud-environment.md
    implementation-status.md
```

Project count: 5 libraries, 6 hosts, 2 tools, 7 test projects. This follows SRS 9.4 ("keep the number of projects manageable") and differs from it in two places, documented here as required by SRS 9.4:
1. Hosts are split into Hub and Node compositions (ADR-002, ADR-015) instead of one `Vnti.Api` and one `Vnti.Workers`.
2. `Vnti.Federation` is a library used by the hub and node processes, because the protocol must be identical on both ends and each process signs with its own keys.

AMAN conventions retained: `Directory.*.props`, central packages, `Result<T>` style service returns, service class naming (`Svc` prefix optional; to confirm), controller per feature folder, CRLF and 4-space indent per `.editorconfig`. Changed from AMAN: `Nullable` enabled and warnings as errors for new code (the SRS asks for analyzers; AMAN disables both).

## 3. Mapping and migrations

- NHibernate convention automapping (`ConventionModelMapper`) applied only to an explicit list of entity types per store, with VNTI-owned conventions (ADR-010 as revised by Ahmad on 14 December 2026). The generated hbm XML per store is committed as a snapshot and CI fails on drift.
- No `SchemaUpdate` or `SchemaExport` in any host. Migrations are versioned SQL scripts per store, executed by `Vnti.Migrator` in a pipeline step or Kubernetes Job before deployment. Tool choice: a small VNTI runner (ordered embedded SQL scripts, checksum table, advisory lock, one transaction per script), no DbUp or FluentMigrator (decided at M0b-1; no dependency added).
- A schema-validation test compares NHibernate mappings to the migrated schema in CI.

## 4. Current layout (ADR-024, ADR-044, 16 December 2026)

Sections 2 and 3 describe the original SRS 9.4 layout. Ahmad chose AMAN's layout and naming instead (ADR-024), and on
16 December the same solution structure as AMAN, with the mobile app the only extra (ADR-044):

```text
Vnti.slnx  global.json  Directory.Build.props  Directory.Packages.props  .editorconfig
Platform/Backplane/  Vnti.Core  Vnti.Infra  Vnti.Contracts  Vnti.Di  Vnti.Api.Common
                     Vnti.Api.Main  Vnti.Api.Integration  Vnti.Api.Workflow  Vnti.Admin  Vnti.UnitTests
Platform/Business/   Vnti.Business.Api.Common  Vnti.Business.Jamaica  Vnti.Business.TrinidadAndTobago  ...  (one gRPC host per country)
Platform/Frontplane/ Vnti.Web.Traveller  Vnti.Web.Government  packages/
Platform/Simulation/ Vnti.Simulation.Api
Platform/Mobile/     Vnti.Wallet.App  Vnti.Wallet.Core  Vnti.Mrtd
Platform/Cloud/      local stack, hosted demo, Vnti.K8s (Helm, helmfile)
Platform/Tests/      Vnti.ArchitectureTests  Vnti.IntegrationTests  load
scripts/             build.sh  test.sh  check-dependencies.sh
.github/workflows/   ci.yml
```

| AMAN | VNTI | Role |
|---|---|---|
| Aman.Api.Main | Vnti.Api.Main | People: traveller, officer, administrator APIs, workflow authoring, payments, scheduled jobs. Runs as a home service or a node (`Deployment:Role`). |
| (integration hub) | Vnti.Api.Integration | The only door to other countries and outside systems: federation receiver, outbox relay, member list sync, Kafka, payment webhooks, verifier tokens, border feeds, national callbacks. Serves no people. |
| Aman.Api.Workflow | Vnti.Api.Workflow | Workflow endpoints and runtime registration, hosted in Main (ADR-007). |
| Aman.Business.* | Vnti.Business.&lt;Country&gt; | One gRPC host per country with adapters to its outside systems; contracts in `Vnti.Contracts/Protos/business.proto`. Holds no case logic. |
| Aman.Contracts | Vnti.Contracts | Federation envelope, credential formats, Business protos; no VNTI dependency. |
| Aman.Admin | Vnti.Admin | The `migrate`, `dev-setup`, `seed` and `trust` commands, no user interface (ADR-052: the former operations console is a section of the government portal). |
| Aman.Web.* | Vnti.Web.Traveller, Vnti.Web.Government | SvelteKit portals. |
| Aman.Simulation | Vnti.Simulation.Api | Simulated providers and government systems. |
| Aman.K8s, Aman.Cicd | Platform/Cloud/Vnti.K8s, .github/workflows | Deployment and CI. |

Inside the projects (ADR-045), as AMAN:

| Project | Folders |
|---|---|
| Vnti.Core | `Domain/Entities`, `Domain/Enums`, `Domain/Constants`, `Domain/Common`, `Domain/Contracts`, `Services/<Area>` (ports and rules) |
| Vnti.Infra | `NHibernate` (mapping, types, listeners, unit of work), `Integration`, `Messaging`, `EventHandlers`, `Settings`, `Caching`, `Security`, `Migrations/<Store>`, `Services/<Area>` |
| Vnti.Api.Main | `Controllers/PublicArea` (sign-in, public pages, wallet issuance), `Controllers/TravellerArea`, `Controllers/TenantArea` (one country's node, under `api/countries/{countryCode}`), `Controllers/AdminArea` (platform staff), `Models/Home`, `Models/Node` |
| Vnti.Api.Workflow | `Controllers` (authoring, library, packages, runs, case workflow control; identity callback for Integration), `Models` |
| Vnti.Api.Integration | `Controllers` (machine tokens, payment webhook, national revocations, movement feeds) |
| Vnti.Api.Common | `Controllers` (federation receiver, public branding, shared staff and access bases), `Filters` (`[CountryScoped]`, `[UnitOfWork]`), `Mvc` (`[VntiDeployment]`, controller registration), `Models`, `Federation` |

Every controller declares the process and deployment kind that serve it with `[VntiDeployment(host, store)]`. Health, readiness and JWKS stay minimal endpoints.

Test dependencies (justification): xunit.v3 on Microsoft.Testing.Platform (the .NET 10 SDK no longer runs xunit.v3 through VSTest); Testcontainers.PostgreSql so integration tests own a disposable PostgreSQL on any machine with Docker; Microsoft.AspNetCore.Mvc.Testing to run the main, integration and Business hosts in process.
