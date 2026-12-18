#!/usr/bin/env bash
# Local cluster only: creates each site's namespace and the Secrets/ConfigMaps the charts expect, from synthetic
# development secrets (Vnti.Admin dev-setup). Never for real keys: production custodians create these Secrets
# themselves (docs/deployment/kubernetes.md).
#   scripts/local-secrets.sh jm,tt,bb,gy,bs,ht,sr,bz,jo [suffix]
# Needs kubectl pointing at the local cluster and the vnti/backplane:local image (build-local-images.sh).
set -euo pipefail
sites="${1:-jm,tt,bb,gy,bs,ht,sr,bz,jo}"
suffix="${2:-local}"
upper_sites="$(echo "$sites" | tr 'a-z' 'A-Z')"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

docker run --rm --user root -v "$work:/out" --entrypoint /bin/sh vnti/backplane:local \
  -c "cd /app/Vnti.Admin && dotnet Vnti.Admin.dll dev-setup /out/secrets $upper_sites && chmod -R a+rX /out/secrets"
s="$work/secrets"
sim_ns="vnti-$(echo "$sites" | cut -d, -f1)-$suffix"

# Compose host names in the generated settings -> in-cluster service names.
rewrite() {
  local file="$1" out="$2"
  sed -E \
    -e "s#http://simulators:8080#http://simulation.$sim_ns.svc.cluster.local#g" \
    -e "s#^(Workflow__AllowedHosts__[0-9]+)=simulators\$#\1=simulation.$sim_ns.svc.cluster.local#" \
    -e "s#http://(home|node)-([a-z]{2})-integration:8080#http://\1-api-integration.vnti-\2-$suffix.svc.cluster.local#g" \
    -e "s#http://(home|node)-([a-z]{2}):8080#http://\1-api-main.vnti-\2-$suffix.svc.cluster.local#g" \
    -e "s#http://business-[a-z]{2}:8080#http://business#g" \
    "$file" | grep -vE '^(Federation__Peers__(home|node)-|ASPNETCORE_ENVIRONMENT=|ObjectStorage__)' > "$out"
}

for site in $(echo "$sites" | tr ',' ' '); do
  ns="vnti-$site-$suffix"
  kubectl create namespace "$ns" --dry-run=client -o yaml | kubectl apply -f -
  kubectl label namespace "$ns" app.kubernetes.io/part-of=vnti vnti.dev/site="$site" --overwrite
  apply() { kubectl -n "$ns" create "$@" --dry-run=client -o yaml | kubectl apply -f -; }

  rewrite "$s/home-$site.env" "$work/home.env"
  rewrite "$s/node-$site.env" "$work/node.env"
  rewrite "$s/business-$site.env" "$work/business.env"
  redis_password="$(head -c 24 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' | head -c 24)"
  echo "Redis__Password=$redis_password" >> "$work/home.env"
  echo "Redis__Password=$redis_password" >> "$work/node.env"
  # ADR-058: the site's RustFS root key; the chart sets ObjectStorage__Enabled and __ServiceUrl.
  rustfs_key="vnti-$site"
  rustfs_secret="$(head -c 24 /dev/urandom | base64 | tr -dc 'A-Za-z0-9' | head -c 24)"
  printf 'ObjectStorage__AccessKey=%s\nObjectStorage__SecretKey=%s\n' "$rustfs_key" "$rustfs_secret" | tee -a "$work/home.env" >> "$work/node.env"

  apply secret generic vnti-home-env --from-env-file="$work/home.env"
  apply secret generic vnti-node-env --from-env-file="$work/node.env"
  apply secret generic vnti-business-env --from-env-file="$work/business.env"
  apply secret generic vnti-postgres-auth --from-file=postgres-password="$s/postgres-password"
  apply secret generic vnti-redis-auth --from-literal=redis-password="$redis_password"
  apply secret generic vnti-rustfs-auth --from-literal=RUSTFS_ACCESS_KEY="$rustfs_key" --from-literal=RUSTFS_SECRET_KEY="$rustfs_secret"
  apply configmap vnti-trust-bundle --from-file=trust-bundle.json="$s/trust-bundle.json"

  # Key files under the names the platform chart reads, plus every file the settings name by path.
  keys=(--from-file=home-token.pem="$s/home-$site-token.pem"
        --from-file=home-federation.pem="$s/home-$site-federation.pem"
        --from-file=home-wallet-provider.pem="$s/home-$site-wallet-provider-ec.pem"
        --from-file=home-wallet-provider-chain.pem="$s/home-$site-wallet-provider-chain.pem"
        --from-file=android-attestation-roots.pem="$s/android-attestation-roots.pem")
  # android-attestation-roots.pem is both a chart key and a path in the settings: add it once.
  for f in $(grep -ho '/secrets/[A-Za-z0-9._-]*' "$work/home.env" | sort -u | grep -v '^/secrets/android-attestation-roots\.pem$'); do keys+=(--from-file="$s/${f#/secrets/}"); done
  apply secret generic vnti-home-keys "${keys[@]}"
  keys=(--from-file=node-token.pem="$s/node-$site-token.pem"
        --from-file=node-credential.pem="$s/node-$site-credential.pem"
        --from-file=node-credential-ec.pem="$s/node-$site-credential-ec.pem"
        --from-file=node-credential-chain.pem="$s/node-$site-credential-chain.pem"
        --from-file=node-federation.pem="$s/node-$site-federation.pem"
        --from-file=node-answers-ec.pem="$s/node-$site-answers-ec.pem"
        --from-file=platform-fee.jwt="$s/platform-fee-$site.jwt")
  for f in $(grep -ho '/secrets/[A-Za-z0-9._-]*' "$work/node.env" | sort -u); do keys+=(--from-file="$s/${f#/secrets/}"); done
  apply secret generic vnti-node-keys "${keys[@]}"

  if [ "$ns" = "$sim_ns" ]; then
    rewrite "$s/simulators.env" "$work/simulators.env"
    apply secret generic vnti-simulation-env --from-env-file="$work/simulators.env"
    keys=()
    for f in $(grep -ho '/secrets/[A-Za-z0-9._-]*' "$work/simulators.env" | sort -u); do keys+=(--from-file="$s/${f#/secrets/}"); done
    apply secret generic vnti-simulation-keys "${keys[@]}"
  fi
  echo "$ns: secrets ready"
done
# Sign-in details of the synthetic accounts.
cp "$s/credentials.txt" "./vnti-local-credentials.txt"
echo "Synthetic sign-ins written to ./vnti-local-credentials.txt"
