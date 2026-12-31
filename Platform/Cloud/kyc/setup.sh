#!/bin/sh
# ADR-075, profile kyc: creates the Face API's database and role, and writes its config file from this stack's generated
# keys to secrets/regula-face-api.yaml (git-ignored). Safe to run again. Keys follow the vendor's config-liveness.yaml.
# timeout: a worker that does not answer for so many seconds is stopped. On a laptop the vendor's 30 cut off a selfie, and
# 120 still did when it was busy (31 December 2026): the restart then takes two minutes more.
set -eu

if [ ! -f /secrets/regula.license ]; then
  echo "Platform/Cloud/secrets/regula.license is missing (or Docker made a folder of it): put the licence from the Regula Client Portal there." >&2
  exit 1
fi

password_file=/secrets/regula-face-api-db-password
[ -s "$password_file" ] || head -c 24 /dev/urandom | od -An -tx1 | tr -d ' \n' > "$password_file"
password=$(cat "$password_file")

export PGHOST=postgres PGUSER=vnti PGDATABASE=postgres
PGPASSWORD=$(cat /secrets/postgres-password)
export PGPASSWORD
[ "$(psql -tAc "SELECT 1 FROM pg_roles WHERE rolname = 'faceapi'")" = 1 ] || psql -v ON_ERROR_STOP=1 -qc "CREATE ROLE faceapi LOGIN"
psql -v ON_ERROR_STOP=1 -qc "ALTER ROLE faceapi PASSWORD '$password'"
[ "$(psql -tAc "SELECT 1 FROM pg_database WHERE datname = 'faceapi'")" = 1 ] || psql -v ON_ERROR_STOP=1 -qc "CREATE DATABASE faceapi OWNER faceapi"

cat > /secrets/regula-face-api.yaml <<EOF
service:
  webServer:
    port: 41101
    workers: 1
    timeout: 300
    demoApp:
      enabled: false
  storage:
    type: s3
    s3:
      accessKey: "$(cat /secrets/rustfs-access-key)"
      accessSecret: "$(cat /secrets/rustfs-secret-key)"
      endpointUrl: "http://rustfs:9000"
  database:
    connectionString: "postgresql://faceapi:$password@postgres:5432/faceapi"
  liveness:
    enabled: true
    ecdhSchema: default
    consistency: strong
    sessions:
      location:
        bucket: faceapi-sessions
        container: faceapi-sessions
        folder: faceapi-sessions
EOF
chmod a+r /secrets/regula-face-api.yaml
echo "Face API configured."
