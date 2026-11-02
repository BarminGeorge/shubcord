#!/usr/bin/env bash
set -euo pipefail

env="${1:?usage: $0 stage|prod}"
ns="shubcord-$env"

kubectl get namespace "$ns" >/dev/null 2>&1 || kubectl create namespace "$ns"
kubectl label namespace "$ns" --overwrite \
  shubcord.io/gateway=true \
  pod-security.kubernetes.io/enforce=restricted >/dev/null

for name in postgres idp-postgres rabbitmq internal-api; do
  if kubectl -n "$ns" get secret "$name" >/dev/null 2>&1; then
    echo "secret/$name exists, skipped"
  else
    kubectl -n "$ns" create secret generic "$name" --from-literal=password="$(openssl rand -hex 16)"
  fi
done

if kubectl -n "$ns" get secret zitadel >/dev/null 2>&1; then
  echo "secret/zitadel exists, skipped"
else
  # ZITADEL требует upper+lower+digit+symbol: префикс гарантирует классы, hex — длину.
  kubectl -n "$ns" create secret generic zitadel \
    --from-literal=masterkey="$(openssl rand -hex 16)" \
    --from-literal=admin-password="Aa1!$(openssl rand -hex 12)"
fi
