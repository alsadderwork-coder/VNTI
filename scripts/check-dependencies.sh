#!/usr/bin/env bash
# Fails when any direct or transitive package has a known vulnerability (NuGet audit data).
set -euo pipefail
cd "$(dirname "$0")/.."
report="$(dotnet list Vnti.slnx package --vulnerable --include-transitive)"
echo "$report"
if grep -q "has the following vulnerable packages" <<<"$report"; then
  echo "Vulnerable packages found." >&2
  exit 1
fi
