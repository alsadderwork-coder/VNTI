#!/usr/bin/env bash
# Runs the test projects. Integration tests need a Docker daemon (Testcontainers starts PostgreSQL).
# Usage: scripts/test.sh [unit|architecture|integration|all]
set -euo pipefail
cd "$(dirname "$0")/.."
configuration="${CONFIGURATION:-Release}"
run() { dotnet test --project "tests/$1" --no-build --configuration "$configuration"; }
case "${1:-all}" in
  unit) run Vnti.UnitTests ;;
  architecture) run Vnti.ArchitectureTests ;;
  integration) run Vnti.IntegrationTests ;;
  all) run Vnti.UnitTests; run Vnti.ArchitectureTests; run Vnti.IntegrationTests ;;
  *) echo "Usage: $0 [unit|architecture|integration|all]" >&2; exit 2 ;;
esac
