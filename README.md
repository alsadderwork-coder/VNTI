# VNTI

Traveller identity verification and destination pre-clearance platform: a Platform Hub (traveller vault, catalogue mirror, trust registry) and one National Node per participating country, each country deciding independently. Requirements: [`docs/VNTI-SRS-001.md`](docs/VNTI-SRS-001.md). Architecture: [`docs/architecture`](docs/architecture), decisions: [`docs/adr`](docs/adr), status: [`docs/implementation-status.md`](docs/implementation-status.md).

## Build and test

Requirements: .NET 10 SDK; Docker for the integration tests (Testcontainers starts PostgreSQL 17).

```bash
scripts/build.sh                 # restore and build, warnings as errors
scripts/test.sh unit             # no external services
scripts/test.sh architecture     # dependency rules, forbidden packages, endpoint guard coverage
scripts/test.sh integration      # PostgreSQL: migrations, mappings, audit chain, country isolation
scripts/check-dependencies.sh    # known-vulnerability audit
```

Apply a store's migrations: `VNTI_MIGRATOR_CONNECTION="<connection string>" dotnet run --project src/tools/Vnti.Migrator -- node SA` (or `hub`, `vault`).

## Rules

- Synthetic data only. No real traveller, biometric, financial or government data, and no secrets, in this repository.
- No `Aman.*`, MediatR, Entity Framework Core or MassTransit (architecture tests fail the build).
- Every new package needs a justification in its pull request. See [`CLAUDE.md`](CLAUDE.md).
- The AMAN reference assessment is kept outside this public repository.
