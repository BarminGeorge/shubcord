#!/usr/bin/env bash
set -euo pipefail

GATEWAY_API_VERSION=v1.6.1

cd "$(dirname "$0")/../.."

kubectl apply --server-side \
  -f "https://github.com/kubernetes-sigs/gateway-api/releases/download/${GATEWAY_API_VERSION}/standard-install.yaml"

kubectl create namespace monitoring --dry-run=client -o yaml | kubectl apply -f -
if ! kubectl -n monitoring get secret grafana >/dev/null 2>&1; then
  kubectl -n monitoring create secret generic grafana \
    --from-literal=admin-user=admin \
    --from-literal=admin-password="$(openssl rand -hex 16)"
fi

helmfile -f deploy/helmfile.yaml.gotmpl -l tier=cluster sync

kubectl wait --for=condition=Programmed gateway/shubcord -n traefik --timeout=60s
