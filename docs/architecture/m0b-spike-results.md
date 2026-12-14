# M0b-1 Spike Results

Date: 14 December 2026
Scope: token service spike and federation envelope spike from `implementation-roadmap.md` M0b, plus the persistence and isolation baseline. Synthetic data only; no AMAN code copied.

## 1. Token service (ADR-020)

| Item | Result | Evidence |
|---|---|---|
| One RS256 key ring per deployment | Built: `SigningKeyRing`, 3072-bit minimum (recommendation; NIST SP 800-57 allows 2048 until 2030) | `src/Vnti.Infrastructure/Security/Tokens` |
| JWKS with RFC 7638 key ids, public parameters only | Built: `/.well-known/jwks.json` on hub and node hosts | `AccessTokenServiceTests`, `CountryBoundaryTests` |
| Rotation without breaking issued tokens | Retired keys stay published and accepted for token lifetime plus skew, then disappear | `Rotation_keeps_old_tokens_valid_until_they_expire_and_then_drops_the_old_key` |
| A node trusts only its own issuer | An AE-signed token is rejected by the SA node (401), even when it claims SA, and the rejection is audited | `CountryBoundaryTests` |
| Key custody | Dev and test hosts use an in-memory key; other environments must mount a PEM (`Tokens:SigningKeyPemPath`). Key manager or HSM choice is still open (data-isolation-strategy section 8 item 4) | `VntiHosting.CreateKeyRing` |
| Not in the spike | Login, password hashing, refresh rotation, lockout, rate limiting, second-factor extension point (M1); machine-client registry (M0b-2) | |

## 2. Federation envelope (ADR-023)

All rejection cases pass (see ADR-023 Consequences). The in-memory replay cache is single-process; replicated deployments need the shared store planned for M0b-2. Transport (mTLS) is not part of this spike.

## 3. Persistence baseline (ADR-010)

| Item | Result |
|---|---|
| Convention automapping on an explicit entity list | `StoreEntities` per store; `VntiMappingConventions` (snake_case, text strings, assigned ids, immutable append-only entities) |
| Mapping snapshot in review | `tests/Vnti.UnitTests/Persistence/Snapshots/*.hbm.xml`; CI fails on drift; regenerate with `VNTI_UPDATE_MAPPING_SNAPSHOTS=1` |
| No runtime schema generation | Session factories run NHibernate's schema validator at start; an unmigrated database fails instead of being changed (tested) |
| Migrations | Own runner (`SqlMigrator`): embedded SQL per store, checksum table, advisory lock, one transaction per script; `Vnti.Migrator` CLI. No DbUp or FluentMigrator |
| `country_code` pinned per node | `CHECK (country_code = '<node>')`; a mis-routed insert fails with a check violation (tested) |
| Hash-chained audit | Chain head row locked per append; 20 concurrent appends form one intact chain; update, delete and truncate refused by trigger; verifier detects a modified row and a removed tail (tested) |
| Finding | NHibernate 5.7.1 `PostgreSQL83Dialect` has no column type for `DbType.DateTimeOffset`, and its `DateTimeOffsetType` cannot read Npgsql 10 timestamptz values (returned as UTC `DateTime`). VNTI adds `VntiPostgreSqlDialect` and `UtcTimestampType` (UTC only, refuses non-UTC) |
| Spike (a) | Each node host holds one session factory, the hub two. Memory and start-up measurement deferred to M0b-2 with the local stack |

## 4. Not yet done in M0b (M0b-2)

mTLS and country-root PKI for transport; machine-client registry (`private_key_jwt` or mTLS); outbox and inbox with Kafka (Confluent.Kafka); Redis cache key prefixing and its AT-015 test; topic ACL test; observability with PII redaction; least-privilege database roles with revoked UPDATE/DELETE grants; secret scanning and SBOM in CI; local docker compose stack with hub and two nodes; Hub workers, node workers and ops console hosts.
