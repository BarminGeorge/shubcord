#!/usr/bin/env bash
set -euo pipefail

GATEWAY_API_VERSION=v1.6.1
TRAEFIK_CHART_VERSION=42.1.1
VICTORIA_LOGS_CHART_VERSION=0.13.10
VECTOR_CHART_VERSION=0.60.0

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

helm repo add vm https://victoriametrics.github.io/helm-charts >/dev/null 2>&1 || true
helm repo add vector https://helm.vector.dev >/dev/null 2>&1 || true
helm repo update vm vector >/dev/null
helm upgrade --install victoria-logs vm/victoria-logs-single \
  --version "$VICTORIA_LOGS_CHART_VERSION" \
  --namespace logging --create-namespace \
  --values deploy/cluster/victoria-logs-values.yaml \
  --wait --timeout 5m
helm upgrade --install vector vector/vector \
  --version "$VECTOR_CHART_VERSION" \
  --namespace logging \
  --values deploy/cluster/vector-values.yaml \
  --wait --timeout 5m
