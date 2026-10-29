#!/usr/bin/env bash
set -euo pipefail

env="${1:?usage: $0 stage|prod}"
ns="shubcord-$env"
helmfile="$(dirname "$0")/../helmfile.yaml.gotmpl"

required=(postgres idp-postgres rabbitmq internal-api)
if helmfile -f "$helmfile" -e "$env" -l name=app template 2>/dev/null | grep 'image: ghcr.io/' >/dev/null; then
  required+=(ghcr)
fi
for name in "${required[@]}"; do
  if ! kubectl -n "$ns" get secret "$name" >/dev/null 2>&1; then
    echo "secret/$name not found in $ns, create it first (see docs/deploy.md)" >&2
    exit 1
  fi
done

if ! helmfile -f "$helmfile" -e "$env" -l tier=app apply; then
  kubectl -n "$ns" logs job/migrate --all-containers --tail=50 || true
  echo "deploy failed, see migrate logs above" >&2
  exit 1
fi
