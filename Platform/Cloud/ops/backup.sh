#!/bin/sh
# Backs up one VNTI database (home, vault or one country's node) with pg_dump custom format.
#   backup.sh <libpq connection URI> <output directory> [label]
# Writes <label>-<UTC timestamp>.dump and a .sha256 beside it. When VNTI_BACKUP_AGE_RECIPIENT is set and
# age(1) is installed, the dump is encrypted to that recipient and the plain file is removed.
# A country's node backup stays in that country: run this inside its own cluster and storage.
set -eu
uri="${1:?connection URI required}"
out="${2:?output directory required}"
label="${3:-vnti}"
stamp=$(date -u +%Y%m%dT%H%M%SZ)
mkdir -p "$out"
file="$out/$label-$stamp.dump"

pg_dump --dbname="$uri" --format=custom --compress=6 --no-owner --no-privileges --file="$file"
pg_restore --list "$file" > /dev/null   # the archive is readable

if [ -n "${VNTI_BACKUP_AGE_RECIPIENT:-}" ]; then
  command -v age > /dev/null || { echo "age is not installed" >&2; exit 1; }
  age --recipient "$VNTI_BACKUP_AGE_RECIPIENT" --output "$file.age" "$file"
  rm -f "$file"
  file="$file.age"
fi

(cd "$out" && sha256sum "$(basename "$file")" > "$(basename "$file").sha256")
echo "$file"

# Keep the newest VNTI_BACKUP_KEEP backups of this label (default 14).
keep="${VNTI_BACKUP_KEEP:-14}"
ls -1t "$out/$label"-*.dump* 2>/dev/null | grep -v '\.sha256$' | tail -n +"$((keep + 1))" | while read -r old; do
  rm -f "$old" "$old.sha256"
done
