#!/usr/bin/env bash
set -euo pipefail

GATEWAY_API_VERSION=v1.6.1

cd "$(dirname "$0")/../.."

kubectl apply --server-side \
  -f "https://github.com/kubernetes-sigs/gateway-api/releases/download/${GATEWAY_API_VERSION}/standard-install.yaml"

kubectl create namespace monitoring --dry-run=client -o yaml | kubectl apply -f -
kubectl create namespace traefik --dry-run=client -o yaml | kubectl apply -f -
if ! kubectl -n monitoring get secret grafana >/dev/null 2>&1; then
  kubectl -n monitoring create secret generic grafana \
    --from-literal=admin-user=admin \
    --from-literal=admin-password="$(openssl rand -hex 16)"
fi

helmfile -f deploy/helmfile.yaml.gotmpl -e stage -l tier=cluster sync

if [ -n "${STAGE_DOMAIN:-}" ]; then
    kubectl wait --for=condition=Ready clusterissuer/letsencrypt --timeout=120s
    kubectl -n traefik wait --for=condition=Ready certificate/shubcord-stage-tls --timeout=600s
fi

. deploy/scripts/idp-lib.sh

rules=()
for file in deploy/values/*.yaml; do
    domain="$(sed -n 's/^domain: *//p' "$file" | tr -d '\r' | head -1)"
    if [ "$file" = deploy/values/stage.yaml ] && [ -n "${STAGE_DOMAIN:-}" ]; then
        domain="$STAGE_DOMAIN"
    fi
    [ -n "$domain" ] && rules+=("    rewrite name auth.$domain traefik.traefik.svc.cluster.local")
done

corefile="$(kubectl -n kube-system get configmap coredns -o jsonpath='{.data.Corefile}' | tr -d '\r')"
missing=()
for rule in "${rules[@]}"; do
    grep -Fq "${rule#    }" <<<"$corefile" || missing+=("$rule")
done

if [ ${#missing[@]} -gt 0 ]; then
    patched="$(printf '%s' "$corefile" | idp_python -c '
import sys
lines = sys.stdin.read().splitlines()
anchor = next((i for i, line in enumerate(lines) if line.strip().startswith("kubernetes ")), None)
if anchor is None:
    anchor = next((i for i, line in enumerate(lines) if line.strip() == "}"), len(lines))
lines[anchor:anchor] = sys.argv[1:]
print("\n".join(lines))
' "${missing[@]}")"
    patch="$(idp_python -c 'import json,sys; print(json.dumps({"data":{"Corefile":sys.argv[1]}}))' "$patched")"
    kubectl -n kube-system patch configmap coredns --type merge -p "$patch"
    kubectl -n kube-system rollout restart deployment/coredns
    kubectl -n kube-system rollout status deployment/coredns --timeout=120s
fi

kubectl wait --for=condition=Programmed gateway/shubcord -n traefik --timeout=60s
