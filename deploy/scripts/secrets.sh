#!/usr/bin/env bash
set -euo pipefail

env="${1:?usage: $0 stage|prod}"
ns="shubcord-$env"

kubectl get namespace "$ns" >/dev/null 2>&1 || kubectl create namespace "$ns"

for name in postgres idp-postgres rabbitmq internal-api; do
  if kubectl -n "$ns" get secret "$name" >/dev/null 2>&1; then
    echo "secret/$name exists, skipped"
  else
    kubectl -n "$ns" create secret generic "$name" --from-literal=password="$(openssl rand -hex 16)"
  fi
done
