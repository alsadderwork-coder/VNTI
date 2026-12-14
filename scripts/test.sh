#!/usr/bin/env bash
# Runs the test projects. Integration tests need a Docker daemon (Testcontainers starts PostgreSQL).
# Usage: scripts/test.sh [unit|architecture|integration|all]
set -euo pipefail
cd "$(dirname "$0")/.."
configuration="${CONFIGURATION:-Release}"
run() { dotnet test --project "$2/$1" --no-build --configuration "$configuration"; }
case "${1:-all}" in
  unit) run Vnti.UnitTests Platform/Backplane ;;
  architecture) run Vnti.ArchitectureTests Platform/Tests ;;
  integration) run Vnti.IntegrationTests Platform/Tests ;;
  all) run Vnti.UnitTests Platform/Backplane; run Vnti.ArchitectureTests Platform/Tests; run Vnti.IntegrationTests Platform/Tests ;;
  *) echo "Usage: $0 [unit|architecture|integration|all]" >&2; exit 2 ;;
esac
