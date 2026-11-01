#!/usr/bin/env bash
# Выкатывает окружение: infra, IdP, настройки IdP, app.
# GITHUB_IDP_CLIENT_ID/GITHUB_IDP_CLIENT_SECRET можно задать в .env или CI.
set -euo pipefail

env="${1:?usage: $0 stage|prod}"
root="$(cd "$(dirname "$0")/../.." && pwd)"
helmfile_file="$root/deploy/helmfile.yaml.gotmpl"
scripts="$root/deploy/scripts"
ns="shubcord-$env"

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

eval "$("$scripts/idp-setup.sh" "$env" --export)"
export IDP_AUDIENCE IDP_CLIENT_ID

if [ -n "${GITHUB_IDP_CLIENT_ID:-}" ] && [ -n "${GITHUB_IDP_CLIENT_SECRET:-}" ]; then
    "$scripts/idp-github.sh" "$env"
else
    echo "skip GitHub IdP: GITHUB_IDP_CLIENT_ID/GITHUB_IDP_CLIENT_SECRET not set (see docs/deploy.md)" >&2
fi

if ! helmfile -f "$helmfile_file" -e "$env" -l name=app sync; then
  kubectl -n "$ns" logs job/migrate --all-containers --tail=50 || true
  echo "deploy failed, see migrate logs above" >&2
  exit 1
fi
