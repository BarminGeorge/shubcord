#!/usr/bin/env bash
# Общая часть скриптов настройки ZITADEL: окружение, port-forward, API.

idp_init() {
    local caller_root
    IDP_ENV="${1:?usage: idp_init <stage|prod>}"
    caller_root="$(cd "$(dirname "${BASH_SOURCE[1]}")/../.." && pwd)"
    IDP_NS="shubcord-$IDP_ENV"
    IDP_DOMAIN="$(sed -n 's/^domain: *//p' "$caller_root/deploy/values/$IDP_ENV.yaml" | tr -d '\r' | head -1)"
    IDP_PORT="$(sed -n 's/^idpPort: *//p' "$caller_root/deploy/charts/app/values.yaml" | tr -d '\r' | head -1)"
    : "${IDP_DOMAIN:?domain not found in deploy/values/$IDP_ENV.yaml}"
    : "${IDP_PORT:?idpPort not found in deploy/charts/app/values.yaml}"
    IDP_AUTHORITY="http://auth.$IDP_DOMAIN:$IDP_PORT"
    IDP_BASE="http://localhost:${IDP_LOCAL_PORT:-18080}"

    kubectl -n "$IDP_NS" port-forward svc/idp-zitadel "${IDP_LOCAL_PORT:-18080}":8080 >/dev/null 2>&1 &
    IDP_PF_PID=$!
    trap 'kill "$IDP_PF_PID" 2>/dev/null || true' EXIT

    IDP_PAT="$(kubectl -n "$IDP_NS" get secret iam-admin-pat -o jsonpath='{.data.pat}' | base64 -d)"

    local code
    for _ in $(seq 1 30); do
        code="$(curl -sS -o /dev/null -m 3 -w '%{http_code}' \
            -H "host: auth.$IDP_DOMAIN:$IDP_PORT" \
            -H "x-zitadel-public-host: auth.$IDP_DOMAIN" \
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
    local args=(-sS -m 15 -X "$method"
        -H "host: auth.$IDP_DOMAIN:$IDP_PORT"
        -H "x-zitadel-public-host: auth.$IDP_DOMAIN"
        -H "authorization: Bearer $IDP_PAT"
        -H "content-type: application/json")
    [ -n "$body" ] && args+=(-d "$body")
    curl "${args[@]}" "$IDP_BASE$path"
}
