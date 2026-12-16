#!/bin/sh
# Applies the SQL migrations of every store of the local stack: per country its home service (home and vault stores) and its node.
set -eu
while IFS='=' read -r key value || [ -n "$key" ]; do
  case "$key" in ''|'#'*) continue ;; esac
  export "$key=$value"
done < /secrets/migrator.env

migrate() {
  VNTI_MIGRATOR_CONNECTION="Host=$VNTI_POSTGRES_HOST;Port=5432;Database=$1;Username=vnti;Password=$VNTI_POSTGRES_PASSWORD" \
    dotnet /app/Vnti.Admin/Vnti.Admin.dll migrate "$2" ${3:-}
}

for country in $(echo "$VNTI_COUNTRIES" | tr ',' ' '); do
  lower=$(echo "$country" | tr 'A-Z' 'a-z')
  migrate "vnti_home_$lower" home
  migrate "vnti_vault_$lower" vault
  migrate "vnti_node_$lower" node "$country"
done
