#!/usr/bin/env bash
set -euo pipefail

env="${1:?usage: $0 stage|prod}"
ns="shubcord-$env"
root="$(dirname "$0")/.."
values="$root/values/$env.yaml"
tag="image.tag=${IMAGE_TAG:-}"

required=(postgres idp-postgres rabbitmq internal-api)
if helm template app "$root/charts/app" -f "$values" --set-string "$tag" | grep 'image: ghcr.io/' >/dev/null; then
  required+=(ghcr)
fi
for name in "${required[@]}"; do
  if ! kubectl -n "$ns" get secret "$name" >/dev/null 2>&1; then
    echo "secret/$name not found in $ns, create it first (see docs/deploy.md)" >&2
    exit 1
  fi
done

echo "--- infra"
helm upgrade --install infra "$root/charts/infra" -n "$ns" -f "$values" --wait --timeout 5m

echo "--- app"
if ! helm upgrade --install app "$root/charts/app" -n "$ns" -f "$values" --set-string "$tag" --wait --timeout 10m; then
  kubectl -n "$ns" logs job/migrate --all-containers --tail=50 || true
  echo "deploy failed, see migrate logs above" >&2
  exit 1
fi
