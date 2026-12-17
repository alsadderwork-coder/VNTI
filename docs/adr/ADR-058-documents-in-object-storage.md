# ADR-058: Encrypted documents in each country's object storage (RustFS)

Status: Accepted for implementation (Ahmad, 17 December 2026, 18:03 UTC, decision card "Yes, next PR after PKD")
Date: 17 December 2026
Deciders: Ahmad (product owner and architect)
Amends: ADR-040 (documents with an application), ADR-045 (RustFS installed, not used), ADR-051 decision 6 (profile documents)
Closes: O20

## Context

Ahmad (18:01 UTC): "Now where the attachments stored in rustfs ?" They were not. Traveller uploads (`traveller_attachment`), the copies each destination receives (`case_attachment`) and financial documents (`financial_document`) were encrypted with the store's field key and kept in a `content_protected` column. RustFS was installed by Helm (ADR-045) but unused. On the card he chose to move documents to RustFS in the PR after the PKD page, with the recommendation: per-country bucket, S3 API, encrypted before upload, PostgreSQL keeps the metadata and the object key.

AMAN, checked read-only on 17 December 2026: `Directory.Packages.props` pins `AWSSDK.S3` "used as S3-compatible client for RustFS / MinIO"; its client uses `ForcePathStyle = true`, `UseHttp` for an `http://` address and region `us-east-1`.

## Decision

1. **Client.** `AWSSDK.S3` (4.1.100), configured as AMAN does (path style, `http` allowed for in-cluster addresses). Settings section `ObjectStorage`: `Enabled`, `ServiceUrl`, `AccessKey`, `SecretKey`, `Region`, `Bucket`, `CreateBucket`. Off by default; off means everything stays as before.
2. **Encrypted before upload.** The home or node encrypts the file exactly as before (field key, AES-GCM through `FieldProtector`) and the object holds that encrypted text. The bucket never sees a plain file; RustFS's own encryption is not relied on.
3. **One bucket per deployment**, so one country's documents are never in another country's bucket: `vnti-home-<cc>` (traveller uploads, financial documents) and `vnti-node-<cc>` (documents received with applications). Object keys are `<area>/<document id>` with areas `traveller-attachments`, `financial-documents`, `case-attachments`.
4. **The row keeps the metadata and the key.** New column `content_key` (Vault 0027, Node 0036) with a check that a row never holds both content and a key. `DocumentContent` decides where content goes and reads either place. A document reused for another application or kept as a profile document gets its own copy of the object, so removing one never removes another.
5. **Removal removes the object**: a traveller deleting an upload, unsent uploads expiring, financial document deletion, retention clearing a case's content, and data-subject erasure (which now also removes the traveller's uploads; copies already sent stay under each destination's retention).
6. **Old content stays readable.** Rows written before the switch keep `content_protected` and are read from PostgreSQL. No mover command.
7. **Where it runs.** Docker Compose gets a `rustfs` service (`rustfs/rustfs:1.0.7`, S3 port 9000, console off, root key from `secrets/rustfs-access-key` and `rustfs-secret-key` written by dev-setup, data in volume `objectdata`); every home and node gets the `ObjectStorage__*` settings. The hosted overlay publishes no RustFS port. Helm: `objectStorage.enabled` (on in local, pilot and Azure values) sets the switch and the address in the ConfigMap; the keys come from the env Secrets.
8. **Backups.** `hosting/backup.sh` also archives the RustFS data folder (after the database dumps) and `restore.sh` puts it back, because documents are no longer in the databases.

## Consequences

- Documents no longer grow the databases or their backups; the S3 API is what a country's own storage (on-premises S3 or a cloud S3 service) will offer.
- The object is written before the row is committed and deleted before the row is changed. A failed commit can leave an encrypted orphan object, or a row whose object is gone, which then reads as "removed". There is no orphan sweep yet (A244).
- The local stack and the local Kubernetes script give the services the RustFS root key. Production should give each home and node a RustFS user that can only use its own bucket, and may create the buckets out of band (`createBucket: false`).
- Fixed on the way: deleting or uploading a profile document (destination `*`) wrote `*` as the audit country and failed with a 500.
- Tests: `ObjectStorageTests` runs the ADR-040 document flow against a real RustFS container (rows hold only keys, each deployment's own bucket, objects hold neither the file nor its base64, deleting the profile copy deletes only its object); every other integration test still runs with object storage off.
