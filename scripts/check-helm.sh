#!/usr/bin/env bash
# Lints and renders the VNTI charts (ADR-045) for every environment's values, as Argo CD and the helmfile combine
# them: platform chart per site (values.yaml, values-<env>.yaml, values-<env>.<site>.yaml) and the Argo CD chart.
# Uses the alpine/helm image so the runner needs only Docker. Shell scripts under Platform/Cloud are syntax-checked.
set -euo pipefail
cd "$(dirname "$0")/.."
helm() { docker run --rm -u "$(id -u):$(id -g)" -e HOME=/tmp -v "$PWD":/work -w /work alpine/helm:3.19.0 "$@"; }
k8s=Platform/Cloud/Vnti.K8s
platform=$k8s/Helm/Charts/platform
for env in k8s-local k8s-pilot k8s-azure; do
  for site in jm tt bb jo; do
    files=(-f "$platform/values.yaml" -f "$platform/values-$env.yaml")
    [ -f "$platform/values-$env.$site.yaml" ] && files+=(-f "$platform/values-$env.$site.yaml")
    helm lint "$platform" "${files[@]}" --set site="$site" > /dev/null
    helm template "vnti-$site" "$platform" "${files[@]}" --set site="$site" --namespace "vnti-$site-${env#k8s-}" > /dev/null
  done
done
helm lint "$k8s/ArgoCd/chart" --set site=jm > /dev/null
helm template vnti-argocd-jm "$k8s/ArgoCd/chart" --set site=jm --namespace argocd > /dev/null
for script in Platform/Cloud/ops/*.sh $k8s/scripts/*.sh; do bash -n "$script"; done
echo "Helm charts and scripts OK."
