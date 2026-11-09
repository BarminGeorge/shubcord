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
    IDP_GH_ID_VAR="GITHUB_IDP_CLIENT_ID_$suffix"
    IDP_GH_SECRET_VAR="GITHUB_IDP_CLIENT_SECRET_$suffix"
    IDP_GH_CLIENT_ID="$(printenv "$IDP_GH_ID_VAR" 2>/dev/null | tr -d '\r' || true)"
    IDP_GH_CLIENT_SECRET="$(printenv "$IDP_GH_SECRET_VAR" 2>/dev/null | tr -d '\r' || true)"
}

idp_init() {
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
    IDP_BASE="http://localhost:${IDP_LOCAL_PORT:-18080}"

    kubectl -n "$IDP_NS" port-forward svc/idp-zitadel "${IDP_LOCAL_PORT:-18080}":8080 >/dev/null 2>&1 &
    IDP_PF_PID=$!
    trap 'kill "$IDP_PF_PID" 2>/dev/null || true' EXIT

    IDP_PAT="$(kubectl -n "$IDP_NS" get secret iam-admin-pat -o jsonpath='{.data.pat}' | base64 -d)"

    local code
    for _ in $(seq 1 30); do
        code="$(curl -sS -o /dev/null -m 3 -w '%{http_code}' \
            -H "host: auth.$IDP_DOMAIN:$IDP_PORT" \
            -H "x-zitadel-public-host: auth.$IDP_DOMAIN:$IDP_PORT" \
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
        -H "host: auth.$IDP_DOMAIN:$IDP_PORT"
        -H "x-zitadel-public-host: auth.$IDP_DOMAIN:$IDP_PORT"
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
