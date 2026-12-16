#!/bin/sh
# Restores a backup made by backup.sh into an EMPTY database, then checks it.
#   restore.sh <backup file (.dump or .dump.age)> <libpq connection URI of the empty target database>
# Steps: verify the checksum, decrypt (age, identity in VNTI_BACKUP_AGE_IDENTITY), pg_restore in one
# transaction, and print the applied migrations so the operator can run Vnti.Admin migrate for newer ones.
# Afterwards verify the audit chain through the API (GET /api/platform/audit/verify or the node's
# audit verification) before the deployment serves traffic again.
set -eu
file="${1:?backup file required}"
uri="${2:?target connection URI required}"

if [ -f "$file.sha256" ]; then
  (cd "$(dirname "$file")" && sha256sum -c "$(basename "$file").sha256" > /dev/null 2>&1) || { echo "checksum mismatch" >&2; exit 1; }
else
  echo "no checksum file beside the backup" >&2
  exit 1
fi

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
dump="$file"
case "$file" in
  *.age)
    command -v age > /dev/null || { echo "age is not installed" >&2; exit 1; }
    age --decrypt --identity "${VNTI_BACKUP_AGE_IDENTITY:?VNTI_BACKUP_AGE_IDENTITY required}" --output "$work/restore.dump" "$file"
    dump="$work/restore.dump"
    ;;
esac

existing=$(psql "$uri" -tAc "select count(*) from information_schema.tables where table_schema = 'public'")
if [ "$existing" != "0" ]; then
  echo "target database is not empty ($existing tables); restore only into an empty database" >&2
  exit 1
fi

pg_restore --dbname="$uri" --no-owner --no-privileges --single-transaction --exit-on-error "$dump"
psql "$uri" -tAc "select count(*) || ' migrations applied, last: ' || max(version) from schema_migrations" 2>/dev/null || true
echo "restored $file"
