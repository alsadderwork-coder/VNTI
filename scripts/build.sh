#!/usr/bin/env bash
# Restore and build the whole solution with warnings as errors. Used by CI and developers;
# the later Azure DevOps pipeline calls the same script.
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet restore Vnti.slnx
dotnet build Vnti.slnx --no-restore --configuration "${CONFIGURATION:-Release}"
