#!/usr/bin/env bash
# Ставит на кластер то, что общее для всех окружений: CRD Gateway API и Traefik.
# Запускается один раз на кластер и при обновлении версий, не в каждом деплое (ADR-004).
set -euo pipefail

GATEWAY_API_VERSION=v1.6.1
TRAEFIK_CHART_VERSION=42.1.1

cd "$(dirname "$0")/../.."

kubectl apply --server-side \
  -f "https://github.com/kubernetes-sigs/gateway-api/releases/download/${GATEWAY_API_VERSION}/standard-install.yaml"

helm repo add traefik https://traefik.github.io/charts >/dev/null 2>&1 || true
helm repo update traefik >/dev/null
helm upgrade --install traefik traefik/traefik \
  --version "$TRAEFIK_CHART_VERSION" \
  --namespace traefik --create-namespace \
  --values deploy/cluster/traefik-values.yaml

kubectl -n traefik rollout status deployment/traefik --timeout=5m

kubectl wait --for=condition=Programmed gateway/shubcord -n traefik --timeout=60s
