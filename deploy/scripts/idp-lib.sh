#!/usr/bin/env bash

# python3 на Linux, python/py на Windows. tr убирает CR из вывода Windows-python.
idp_python() {
    local py
    if command -v python3 >/dev/null 2>&1; then
        py=(python3)
    elif command -v python >/dev/null 2>&1; then
        py=(python)
    elif command -v py >/dev/null 2>&1; then
        py=(py -3)
    else
        echo "python3/py not found: needed to parse ZITADEL API responses" >&2
        return 1
    fi
    MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' "${py[@]}" "$@" | tr -d '\r'
}

idp_github_creds() {
    local suffix
    suffix="$(printf '%s' "${1:?usage: idp_github_creds <stage|prod>}" | tr '[:lower:]' '[:upper:]')"
    IDP_GH_ID_VAR="IDP_GITHUB_CLIENT_ID_$suffix"
    IDP_GH_SECRET_VAR="IDP_GITHUB_CLIENT_SECRET_$suffix"
    IDP_GH_CLIENT_ID="$(printenv "$IDP_GH_ID_VAR" 2>/dev/null | tr -d '\r' || true)"
    IDP_GH_CLIENT_SECRET="$(printenv "$IDP_GH_SECRET_VAR" 2>/dev/null | tr -d '\r' || true)"
    if [ -z "$IDP_GH_CLIENT_ID" ] && [ -z "$IDP_GH_CLIENT_SECRET" ]; then
        IDP_GH_ID_VAR="GITHUB_IDP_CLIENT_ID_$suffix"
        IDP_GH_SECRET_VAR="GITHUB_IDP_CLIENT_SECRET_$suffix"
        IDP_GH_CLIENT_ID="$(printenv "$IDP_GH_ID_VAR" 2>/dev/null | tr -d '\r' || true)"
        IDP_GH_CLIENT_SECRET="$(printenv "$IDP_GH_SECRET_VAR" 2>/dev/null | tr -d '\r' || true)"
    fi
}

idp_init() {
    if [ -n "${IDP_COMPOSE_PAT_FILE:-}" ]; then
        IDP_DOMAIN=stage.shubcord.localhost
        IDP_PORT=8000
        IDP_AUTHORITY="http://auth.$IDP_DOMAIN:$IDP_PORT"
        IDP_WEB="http://$IDP_DOMAIN:$IDP_PORT"
        IDP_AUTH_HOST="auth.$IDP_DOMAIN:$IDP_PORT"
        IDP_SCHEME=http
        IDP_BASE=http://zitadel:8000
        IDP_PAT="$(cat "$IDP_COMPOSE_PAT_FILE")"
        return
    fi

    local caller_root
    IDP_ENV="${1:?usage: idp_init <stage|prod>}"
    caller_root="$(cd "$(dirname "${BASH_SOURCE[1]:-${BASH_SOURCE[0]}}")/../.." && pwd)"
    IDP_NS="shubcord-$IDP_ENV"
    IDP_DOMAIN="$(sed -n 's/^domain: *//p' "$caller_root/deploy/values/$IDP_ENV.yaml" | tr -d '\r' | head -1)"
    IDP_PORT="$(sed -n 's/^idpPort: *//p' "$caller_root/deploy/charts/app/values.yaml" | tr -d '\r' | head -1)"
    : "${IDP_DOMAIN:?domain not found in deploy/values/$IDP_ENV.yaml}"
    : "${IDP_PORT:?idpPort not found in deploy/charts/app/values.yaml}"
    IDP_AUTHORITY="http://auth.$IDP_DOMAIN:$IDP_PORT"
    IDP_WEB="http://$IDP_DOMAIN:$IDP_PORT"
    IDP_AUTH_HOST="auth.$IDP_DOMAIN:$IDP_PORT"
    IDP_SCHEME=http
    if [ "$IDP_ENV" = stage ] && [ -n "${STAGE_DOMAIN:-}" ]; then
        IDP_AUTH_HOST="auth.$STAGE_DOMAIN"
        IDP_SCHEME=https
        IDP_AUTHORITY="https://$IDP_AUTH_HOST"
        IDP_WEB="https://$STAGE_DOMAIN"
    fi
    IDP_BASE="http://localhost:${IDP_LOCAL_PORT:-18080}"

    kubectl -n "$IDP_NS" port-forward svc/idp-zitadel "${IDP_LOCAL_PORT:-18080}":8080 >/dev/null 2>&1 &
    IDP_PF_PID=$!
    trap 'kill "$IDP_PF_PID" 2>/dev/null || true' EXIT

    IDP_PAT="$(kubectl -n "$IDP_NS" get secret iam-admin-pat -o jsonpath='{.data.pat}' | base64 -d)"

    local code
    for _ in $(seq 1 30); do
        code="$(curl -sS -o /dev/null -m 3 -w '%{http_code}' \
            -H "host: $IDP_AUTH_HOST" \
            -H "x-zitadel-public-host: $IDP_AUTH_HOST" -H "x-forwarded-proto: $IDP_SCHEME" \
            -H "authorization: Bearer $IDP_PAT" \
            "$IDP_BASE/management/v1/orgs/me" 2>/dev/null || true)"
        [ "$code" = 200 ] && return 0
        sleep 1
    done
    echo "ZITADEL API в $IDP_NS не ответил" >&2
    return 1
}

idp_api() {
    local method="$1" path="$2" body="${3:-}"
    local fail=(-f)
    [ "${IDP_FAIL_WITH_BODY:-0}" = 1 ] && fail=(--fail-with-body)
    local args=(-sS "${fail[@]}" -m 15 -X "$method"
        -H "host: $IDP_AUTH_HOST"
        -H "x-zitadel-public-host: $IDP_AUTH_HOST" -H "x-forwarded-proto: $IDP_SCHEME"
        -H "authorization: Bearer $IDP_PAT"
        -H "content-type: application/json")
    [ -n "$body" ] && args+=(-d "$body")
    curl "${args[@]}" "$IDP_BASE$path"
}

idp_api_update() {
    local out
    if out="$(IDP_FAIL_WITH_BODY=1 idp_api "$@" 2>&1)"; then
        return 0
    fi
    grep -Eqi 'no changes|has not been changed|not been changed' <<<"$out" && return 0
    printf '%s\n' "$out" >&2
    return 1
}

idp_sync_frontend_env() {
    local root="$1" authority="$2" client_id="$3" project_id="$4" github_idp_id="$5"
    local env_file="$root/frontend/shubcord/.env"
    local example_file="$root/frontend/shubcord/.env.example"

    [ -d "$root/frontend/shubcord" ] || return 0

    if command -v cygpath >/dev/null 2>&1; then
        env_file="$(cygpath -w "$env_file" 2>/dev/null || printf '%s' "$env_file")"
        example_file="$(cygpath -w "$example_file" 2>/dev/null || printf '%s' "$example_file")"
    fi

    idp_python -c '
import sys, os

def norm(p):
    if len(p) >= 3 and p[0] == "/" and p[2] == "/" and p[1].isalpha():
        return f"{p[1].upper()}:{p[2:]}"
    return p

env_path, example_path, authority, client_id, project_id, github_id = sys.argv[1:7]
env_path = norm(env_path)
example_path = norm(example_path)

updates = {
    "VITE_APP_AUTH_AUTHORITY": authority,
    "VITE_APP_AUTH_CLIENT_ID": client_id,
    "VITE_APP_AUTH_PROJECT_ID": project_id,
    "VITE_APP_AUTH_GITHUB_IDP_ID": github_id,
}

lines = []
if os.path.exists(env_path):
    with open(env_path, "r", encoding="utf-8") as f:
        lines = f.read().splitlines()
elif os.path.exists(example_path):
    with open(example_path, "r", encoding="utf-8") as f:
        lines = f.read().splitlines()

seen = set()
new_lines = []
for line in lines:
    stripped = line.strip()
    if stripped and not stripped.startswith("#") and "=" in stripped:
        key = stripped.split("=", 1)[0].strip()
        if key in updates:
            new_lines.append(f"{key}={updates[key]}")
            seen.add(key)
            continue
    new_lines.append(line)

for key, val in updates.items():
    if key not in seen:
        new_lines.append(f"{key}={val}")

with open(env_path, "w", encoding="utf-8", newline="\n") as f:
    f.write("\n".join(new_lines) + "\n")
' "$env_file" "$example_file" "$authority" "$client_id" "$project_id" "$github_idp_id"

    echo "synced $env_file with IdP configuration"
}
