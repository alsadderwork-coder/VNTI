#!/usr/bin/env bash
# Lints the Helm charts and renders them with pilot-like values. Uses the alpine/helm image so the runner
# needs only Docker. Shell scripts under Platform/Cloud/ops are syntax-checked too.
set -euo pipefail
cd "$(dirname "$0")/.."
helm() { docker run --rm -u "$(id -u):$(id -g)" -e HOME=/tmp -v "$PWD":/work -w /work alpine/helm:3.19.0 "$@"; }
charts=Platform/Cloud/Vnti.K8s/Helm/charts
helm lint "$charts/vnti-backplane" --set secretEnvName=env --set migration.country=JM
helm lint "$charts/vnti-portal"
helm template node "$charts/vnti-backplane" --set secretEnvName=env --set migration.country=JM \
  --set secretFilesName=keys --set trustBundleConfigMap=trust --set pinnedRootsConfigMap=pinned \
  --set backup.enabled=true --set backup.claimName=backups --set ingress.enabled=true \
  --set 'ingress.hosts[0].host=node.example.invalid' > /dev/null
helm template home "$charts/vnti-backplane" --set secretEnvName=env --set 'migration.stores={home,vault}' > /dev/null
helm template portal "$charts/vnti-portal" --set env.ORIGIN=https://portal.example.invalid > /dev/null
for script in Platform/Cloud/ops/*.sh; do sh -n "$script"; done
echo "Helm charts and ops scripts OK."
