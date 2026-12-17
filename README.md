# VNTI

Traveller identity verification and destination pre-clearance platform. Each member country runs a traveller home service (its citizens' profiles and KYC) and a National Node (applications to it as a destination), linked country to country by signed federation messages, with no central hub; each country decides independently. Requirements: [`docs/VNTI-SRS-001.md`](docs/VNTI-SRS-001.md). Architecture: [`docs/architecture`](docs/architecture), decisions: [`docs/adr`](docs/adr), status: [`docs/implementation-status.md`](docs/implementation-status.md).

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

Apply a store's migrations: `VNTI_MIGRATOR_CONNECTION="<connection string>" dotnet run --project Platform/Backplane/Vnti.Admin -- migrate node JM` (or `home`, `vault`).

## Layout

| Path | Contents |
|---|---|
| `Platform/Backplane` | .NET (ADR-044, AMAN layout): `Vnti.Core` (domain, ports, policy), `Vnti.Infra` (NHibernate, services, Business gRPC clients), `Vnti.Contracts` (federation and credential formats, Business protos), `Vnti.Api.Common`, `Vnti.Di`, `Vnti.Api.Main` (people: traveller, officer, workflow, payments), `Vnti.Api.Integration` (the only door to other countries and outside systems), `Vnti.Api.Workflow`, `Vnti.Admin` (`migrate`, `dev-setup`, `seed` and `trust` commands; ADR-052 moved the former operations console into the government portal), unit tests |
| `Platform/Business` | One gRPC host per country, named after it (`Vnti.Business.Jamaica`, `Vnti.Business.TrinidadAndTobago`, ...), with adapters to that country's outside systems; `Vnti.Business.Api.Common` holds the host, the services and the simulator defaults |
| `Platform/Frontplane` | SvelteKit portals `Vnti.Web.Traveller` and `Vnti.Web.Government`, shared UI and session packages (`packages/`) |
| `Platform/Simulation` | `Vnti.Simulation.Api`: simulated providers and government systems for development and the demo |
| `Platform/Mobile` | Android wallet app, `Vnti.Wallet.Core`, `Vnti.Mrtd` (passport chip reading) |
| `Platform/Cloud` | Docker Compose local stack and hosted demo, `Vnti.K8s` (Helm charts and helmfile) |
| `Platform/Tests` | Architecture and integration tests, load test |

## Rules

- Synthetic data only. No real traveller, biometric, financial or government data, and no secrets, in this repository.
- No `Aman.*`, MediatR or Entity Framework Core; MassTransit only on the open-source 8.x line and only in the messaging plumbing (architecture tests fail the build).
- Every new package needs a justification in its pull request. See [`CLAUDE.md`](CLAUDE.md).
- The AMAN reference assessment is kept outside this public repository.
