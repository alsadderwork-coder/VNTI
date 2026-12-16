#!/usr/bin/env bash
# Builds the three VNTI images for a local cluster whose container runtime shares the machine's Docker (Rancher
# Desktop with dockerd, Docker Desktop). k3d/kind: import them afterwards (k3d image import / kind load docker-image).
set -euo pipefail
root="$(cd "$(dirname "$0")/../../../.." && pwd)"
tag="${1:-local}"
docker build -f "$root/Platform/Cloud/docker/backplane.Dockerfile" -t "vnti/backplane:$tag" "$root/Platform/Backplane"
docker build -f "$root/Platform/Cloud/docker/portal.Dockerfile" --build-arg APP=Vnti.Web.Traveller -t "vnti/traveller-portal:$tag" "$root/Platform/Frontplane"
docker build -f "$root/Platform/Cloud/docker/portal.Dockerfile" --build-arg APP=Vnti.Web.Government -t "vnti/government-portal:$tag" "$root/Platform/Frontplane"
