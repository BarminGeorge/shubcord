#!/usr/bin/env bash
# Выкатывает окружение по фазам: infra -> migrate -> app (docs/ci-cd.md).
# Упала миграция, значит новые версии сервисов не выкатываются.
# Usage: deploy/scripts/deploy.sh stage|prod
set -euo pipefail

env="${1:?usage: $0 stage|prod}"
ns="shubcord-$env"
overlay="$(dirname "$0")/../$env"

apply_phase() {
  kubectl apply --server-side -k "$overlay" -l "shubcord.io/phase=$1"
}

required=(postgres idp-postgres rabbitmq)
if kubectl kustomize "$overlay" | grep -q 'image: ghcr.io/'; then
  required+=(ghcr)
fi
for name in "${required[@]}"; do
  if ! kubectl -n "$ns" get secret "$name" >/dev/null 2>&1; then
    echo "secret/$name not found in $ns, create it first (see docs/deploy.md)" >&2
    exit 1
  fi
done

echo "--- infra"
apply_phase infra
kubectl -n "$ns" rollout status statefulset --timeout=5m

echo "--- migrate"
kubectl -n "$ns" delete job migrate --ignore-not-found
apply_phase migrate
for _ in $(seq 150); do
  status="$(kubectl -n "$ns" get job migrate \
    -o jsonpath='{.status.conditions[?(@.status=="True")].type}')"
  [[ "$status" == *Complete* || "$status" == *Failed* ]] && break
  sleep 2
done
kubectl -n "$ns" logs job/migrate --all-containers --tail=50 || true
if [[ "$status" != *Complete* ]]; then
  echo "migration failed, services were not updated" >&2
  exit 1
fi

echo "--- app"
apply_phase app
kubectl -n "$ns" rollout status deployment --timeout=5m
