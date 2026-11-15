#!/usr/bin/env bash
set -euo pipefail

env="${1:-stage}"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
scripts="$root/deploy/scripts"

# shellcheck source=idp-lib.sh
. "$scripts/idp-lib.sh"
idp_init "$env"

setup_out="$("$scripts/idp-setup.sh" "$env" --export)"
eval "$setup_out"

IDP_GITHUB_ID=""
if [ -f "$root/deploy/.env" ]; then
    set -a
    # shellcheck disable=SC1091
    . "$root/deploy/.env"
    set +a
fi

idp_github_creds "$env"
if [ -n "$IDP_GH_CLIENT_ID" ] && [ -n "$IDP_GH_CLIENT_SECRET" ]; then
    github_out="$("$scripts/idp-github.sh" "$env")"
    eval "$github_out"
else
    idp_id="$(idp_api POST /admin/v1/idps/templates/_search '{}' 2>/dev/null \
        | idp_python -c 'import json,sys
try:
    r=[p for p in json.load(sys.stdin).get("result",[]) if p.get("type")=="PROVIDER_TYPE_GITHUB"]
    print(r[0]["id"] if r else "")
except Exception:
    pass' || true)"
    if [ -n "$idp_id" ]; then
        IDP_GITHUB_ID="$idp_id"
    fi
fi

domain="$(sed -n 's/^domain: *//p' "$root/deploy/values/$env.yaml" | tr -d '\r' | head -1)"
idp_port="$(sed -n 's/^idpPort: *//p' "$root/deploy/charts/app/values.yaml" | tr -d '\r' | head -1)"
idp_sync_frontend_env "$root" "http://auth.$domain:$idp_port" "$IDP_CLIENT_ID" "$IDP_AUDIENCE" "$IDP_GITHUB_ID"
