#!/bin/sh
# Restores a hosted demo from one folder written by backup.sh: the secrets folder, every database and the RustFS documents.
#   Platform/Cloud/hosting/restore.sh /var/backups/vnti/<timestamp>
# Replaces the current data. The application services are stopped first and started again at the end.
set -eu
cloud="$(cd "$(dirname "$0")/.." && pwd)"
source="${1:?backup folder required}"
[ -f "$source/SHA256SUMS" ] || { echo "$source has no SHA256SUMS; not a backup folder" >&2; exit 1; }
(cd "$source" && sha256sum -c --quiet SHA256SUMS)

compose() { docker compose --project-directory "$cloud" -f "$cloud/docker-compose.yml" -f "$cloud/docker-compose.hosted.yml" "$@"; }

# Everything except the database and the proxy stops, so nothing writes during the restore.
apps=$(compose ps --services --status running | grep -v -x -e postgres -e proxy -e rustfs || true)
[ -z "$apps" ] || compose stop $apps

rm -rf "$cloud/secrets.restoring" && mkdir "$cloud/secrets.restoring"
tar -C "$cloud/secrets.restoring" -xzf "$source/secrets.tar.gz"
rm -rf "$cloud/secrets.previous" && mv "$cloud/secrets" "$cloud/secrets.previous" && mv "$cloud/secrets.restoring/secrets" "$cloud/secrets" && rmdir "$cloud/secrets.restoring"

for dump in "$source"/vnti_*.dump; do
  db=$(basename "$dump" .dump)
  compose exec -T postgres psql -U vnti -d postgres -v ON_ERROR_STOP=1 -q \
    -c "select pg_terminate_backend(pid) from pg_stat_activity where datname = '$db' and pid <> pg_backend_pid()" \
    -c "drop database if exists \"$db\"" -c "create database \"$db\""
  compose exec -T postgres pg_restore -U vnti -d "$db" --no-owner --no-privileges --exit-on-error < "$dump"
done

# ADR-058: replace the RustFS data folder (older backups have none: documents were in the databases then).
if [ -f "$source/objects.tar.gz" ]; then
  compose stop rustfs
  compose run --rm --no-deps -T --entrypoint sh rustfs -c 'find /data -mindepth 1 -delete && tar -C /data -xzf -' < "$source/objects.tar.gz"
  compose start rustfs
fi

[ -z "$apps" ] || compose start $apps
echo "Restored from $source. The secrets in use before are in $cloud/secrets.previous; delete them once the demo works."
