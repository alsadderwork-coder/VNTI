# VNTI

Traveller identity verification and destination pre-clearance platform: a Platform Hub (traveller vault, catalogue mirror, trust registry) and one National Node per participating country, each country deciding independently. Requirements: [`docs/VNTI-SRS-001.md`](docs/VNTI-SRS-001.md). Architecture: [`docs/architecture`](docs/architecture), decisions: [`docs/adr`](docs/adr), status: [`docs/implementation-status.md`](docs/implementation-status.md).

## Run the pilot locally

```bash
docker compose -f Platform/Cloud/docker-compose.yml up --build -d
```

Then open the traveller portal at http://localhost:3000. Sign-ins for officers and the platform reviewer are written to `Platform/Cloud/secrets/credentials.txt` on first start. Full guide, addresses, walkthrough and simulator test triggers: [`docs/development/local-stack.md`](docs/development/local-stack.md).

## Build and test

Requirements: .NET 10 SDK; Docker for the integration tests (Testcontainers starts PostgreSQL 17); Node 22 for the portals (`cd Platform/Frontplane && npm install && npm run check && npm run build`).

```bash
scripts/build.sh                 # restore and build, warnings as errors
scripts/test.sh unit             # no external services
scripts/test.sh architecture     # dependency rules, forbidden packages, endpoint guard coverage
scripts/test.sh integration      # PostgreSQL: migrations, mappings, audit chain, isolation, end-to-end pilot walkthroughs
scripts/check-dependencies.sh    # known-vulnerability audit
```

Apply a store's migrations: `VNTI_MIGRATOR_CONNECTION="<connection string>" dotnet run --project Platform/Backplane/Vnti.Migrator -- node JM` (or `hub`, `vault`).

## Layout

| Path | Contents |
|---|---|
| `Platform/Backplane` | .NET: `Vnti.Core` (domain, contracts, policy), `Vnti.Infra` (NHibernate, services, providers), `Vnti.Federation`, `Vnti.Api.Common`, `Vnti.Di`, `Vnti.Api.Home`, `Vnti.Api.Node`, `Vnti.Api.Workflow`, `Vnti.Migrator`, `Vnti.Simulators`, `Vnti.DevSetup`, unit tests |
| `Platform/Frontplane` | SvelteKit traveller and government portals (`apps/`), shared UI and session packages (`packages/`), Blazor operations console (`Vnti.OpsConsole`) |
| `Platform/Cloud` | Docker Compose local stack |
| `Platform/Tests` | Architecture and integration tests |

## Rules

- Synthetic data only. No real traveller, biometric, financial or government data, and no secrets, in this repository.
- No `Aman.*`, MediatR, Entity Framework Core or MassTransit (architecture tests fail the build).
- Every new package needs a justification in its pull request. See [`CLAUDE.md`](CLAUDE.md).
- The AMAN reference assessment is kept outside this public repository.
