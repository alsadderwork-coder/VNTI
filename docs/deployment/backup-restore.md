# Backup and restore

Each store is backed up on its own and stays where it lives: each country's home service, vault and node in that country. A backup of one country's node never goes to another country or to the operator.

## What to back up

| Store | Database | Holds | Note |
| --- | --- | --- | --- |
| Home service | `vnti_home_<cc>` | that country's traveller accounts, catalogue copy, trust store, carrier policies, staff, audit | One per member country (ADR-031) |
| Vault | `vnti_vault_<cc>` | that home service's traveller profiles and evidence (field-encrypted), disclosure log, audit | Back up together with `vnti_home_<cc>`: messages between them are matched by id. |
| Node | `vnti_node_<cc>` | that country's applications, decisions, authorisations, payments, audit | |

Personal fields are encrypted with AES-256-GCM before they reach the database, so a dump does not expose them without the field keys. The keys are not in the dump and must be backed up separately by the key custodians. A restore without the matching key ids cannot read those fields.

## Methods

1. Preferred: the site's PostgreSQL backup (continuous archiving with point-in-time recovery, from the operator or managed service). This gives the shortest recovery point.
2. Logical dumps with `Platform/Cloud/ops/backup.sh`, or the chart's CronJob (`backup.enabled`, `backup.claimName`). Use them in addition to 1, or alone in small pilots.

`backup.sh <uri> <dir> [label]` runs `pg_dump --format=custom`, checks the archive is readable, optionally encrypts it to an age recipient (`VNTI_BACKUP_AGE_RECIPIENT`), writes a SHA-256 checksum and keeps the newest `VNTI_BACKUP_KEEP` (14) files per label.

## Restore

1. Stop the release (scale the deployment to zero) so no job or relay writes during the restore.
2. Create an empty database with the original name, or point the release at a new one.
3. `restore.sh <file> <uri>`: verifies the checksum, decrypts with `VNTI_BACKUP_AGE_IDENTITY` when the file is `.age`, refuses a non-empty target and restores in a single transaction.
4. Run the migration job (or `helmfile apply`) so migrations newer than the backup are applied.
5. Start the release and check the audit chain: `GET /api/platform/audit/verify` on the home service (home and vault), and the node's audit verification for a node. A broken chain is an incident: keep the restored copy aside and investigate before serving.
6. Federation catches up by itself: unsent outbox rows are sent again and the receivers' inbox ignores messages they already applied. Messages a peer sent after the backup point and that the restored store had already acknowledged are not resent; compare the peer's outbox for the gap and ask it to republish (catalogue and carrier policy republish exist for this).

## Tested

`backup.sh` and `restore.sh` were run against PostgreSQL 17 (Alpine): a dump restored with its row count intact, a second restore into a non-empty database was refused, and a tampered file failed the checksum. The chart CronJob renders with `helm template`; it has not run on a cluster yet. Point-in-time recovery depends on the site's PostgreSQL setup and is not tested here.

## Targets to agree per site

Recovery point and recovery time objectives are not set in the SRS. Propose them with each country at onboarding (runbook step 9) and size the backup method to them.
