#!/bin/sh
# Nightly backup of a hosted demo (deployment/hostinger.md): every VNTI database of the running stack, in pg_dump
# custom format, the RustFS documents volume (ADR-058: encrypted documents live there, not in PostgreSQL), plus the secrets folder (field keys, signing keys, trust bundle). Without the secrets the vault
# backups cannot be read, so the two are kept together.
#   Platform/Cloud/hosting/backup.sh [output directory]      default /var/backups/vnti
# Cron (as root, 02:30 server time):  30 2 * * * /opt/vnti/Platform/Cloud/hosting/backup.sh >> /var/log/vnti-backup.log 2>&1
# Keeps VNTI_BACKUP_KEEP days (default 7). Copy the output off the server too: a server snapshot is not an off-site copy.
set -eu
cloud="$(cd "$(dirname "$0")/.." && pwd)"
out="${1:-/var/backups/vnti}"
keep="${VNTI_BACKUP_KEEP:-7}"
stamp=$(date -u +%Y%m%dT%H%M%SZ)
target="$out/$stamp"
mkdir -p "$target"
chmod 700 "$out" "$target"

compose() { docker compose --project-directory "$cloud" -f "$cloud/docker-compose.yml" -f "$cloud/docker-compose.hosted.yml" "$@"; }

databases=$(compose exec -T postgres psql -U vnti -d postgres -tAc "select datname from pg_database where datname like 'vnti\_%' order by 1")
for db in $databases; do
  compose exec -T postgres pg_dump -U vnti --format=custom --compress=6 --no-owner --no-privileges "$db" > "$target/$db.dump"
  # The archive must list cleanly, or the backup is not usable.
  compose exec -T postgres pg_restore --list < "$target/$db.dump" > /dev/null
done

# ADR-058: the documents (encrypted objects) are only in RustFS; copy its data folder after the databases, so every
# object a backed-up row points to is in the archive (an object written after the dump is harmless).
compose exec -T rustfs tar -C /data -czf - . > "$target/objects.tar.gz"
gzip -t "$target/objects.tar.gz"
tar -C "$cloud" -czf "$target/secrets.tar.gz" secrets
(cd "$target" && sha256sum ./* > SHA256SUMS)
echo "$(date -u +%FT%TZ) backup written to $target ($(echo "$databases" | wc -w) databases)"

# Remove backups older than the retention period.
find "$out" -mindepth 1 -maxdepth 1 -type d -mtime +"$keep" -exec rm -rf {} +
