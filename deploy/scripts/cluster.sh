#!/usr/bin/env bash
set -euo pipefail

GATEWAY_API_VERSION=v1.6.1

cd "$(dirname "$0")/../.."

kubectl apply --server-side \
  -f "https://github.com/kubernetes-sigs/gateway-api/releases/download/${GATEWAY_API_VERSION}/standard-install.yaml"

helmfile -f deploy/helmfile.yaml.gotmpl -l tier=cluster apply

kubectl wait --for=condition=Programmed gateway/shubcord -n traefik --timeout=60s
