#!/usr/bin/env bash
set -euo pipefail

env="${1:?usage: $0 stage|prod}"
root="$(cd "$(dirname "$0")/../.." && pwd)"
helmfile_file="$root/deploy/helmfile.yaml.gotmpl"
scripts="$root/deploy/scripts"
ns="shubcord-$env"

# shellcheck source=idp-lib.sh
. "$scripts/idp-lib.sh"

if [ -f "$root/deploy/.env" ]; then
    set -a
    # shellcheck disable=SC1091
    . "$root/deploy/.env"
    set +a
fi

rendered="$(helmfile -f "$helmfile_file" -e "$env" -l name=app template)"

required=(postgres idp-postgres rabbitmq internal-api zitadel)
if grep 'image: ghcr.io/' >/dev/null <<<"$rendered"; then
  required+=(ghcr)
fi
for name in "${required[@]}"; do
  if ! kubectl -n "$ns" get secret "$name" >/dev/null 2>&1; then
    echo "secret/$name not found in $ns, create it first (see docs/deploy.md)" >&2
    exit 1
  fi
done

helmfile -f "$helmfile_file" -e "$env" -l name=infra sync
helmfile -f "$helmfile_file" -e "$env" -l name=idp sync

setup_out="$("$scripts/idp-setup.sh" "$env" --export)"
eval "$setup_out"
export IDP_AUDIENCE IDP_CLIENT_ID

IDP_GITHUB_ID=""
idp_github_creds "$env"
if [ -n "$IDP_GH_CLIENT_ID" ] && [ -n "$IDP_GH_CLIENT_SECRET" ]; then
    github_out="$("$scripts/idp-github.sh" "$env")"
    eval "$github_out"
else
    echo "skip GitHub IdP: $IDP_GH_ID_VAR/$IDP_GH_SECRET_VAR not set (see docs/deploy.md)" >&2
fi
export IDP_GITHUB_ID

domain="$(sed -n 's/^domain: *//p' "$root/deploy/values/$env.yaml" | tr -d '\r' | head -1)"
idp_port="$(sed -n 's/^idpPort: *//p' "$root/deploy/charts/app/values.yaml" | tr -d '\r' | head -1)"
idp_sync_frontend_env "$root" "http://auth.$domain:$idp_port" "$IDP_CLIENT_ID" "$IDP_AUDIENCE" "$IDP_GITHUB_ID"

if ! helmfile -f "$helmfile_file" -e "$env" -l name=app sync; then
  kubectl -n "$ns" logs job/migrate --all-containers --tail=50 || true
  echo "deploy failed, see migrate logs above" >&2
  exit 1
fi

if kubectl -n "$ns" get service idp-actions >/dev/null 2>&1; then
    "$scripts/idp-actions.sh" "$env"
else
    echo "skip idp actions: service/idp-actions not found" >&2
fi
