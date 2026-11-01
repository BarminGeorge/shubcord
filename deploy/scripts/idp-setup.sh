#!/usr/bin/env bash
# Создаёт в ZITADEL проект и OIDC-приложение SPA (redirect URI, PKCE),
# если их ещё нет, и печатает id для deploy/values/<env>.yaml.
set -euo pipefail

env="${1:?usage: $0 <stage|prod>}"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
ns="shubcord-$env"

domain="$(sed -n 's/^domain: *//p' "$root/deploy/values/$env.yaml" | tr -d '\r' | head -1)"
idp_port="$(sed -n 's/^idpPort: *//p' "$root/deploy/charts/app/values.yaml" | tr -d '\r' | head -1)"
: "${domain:?domain not found in deploy/values/$env.yaml}"
: "${idp_port:?idpPort not found in deploy/charts/app/values.yaml}"

authority="http://auth.$domain:$idp_port"
local_port=18080
base="http://localhost:$local_port"

pf_pid=""
cleanup() {
    [ -n "$pf_pid" ] && kill "$pf_pid" 2>/dev/null || true
}
trap cleanup EXIT

kubectl -n "$ns" port-forward svc/idp-zitadel "$local_port":8080 >/dev/null 2>&1 &
pf_pid=$!

pat="$(kubectl -n "$ns" get secret iam-admin-pat -o jsonpath='{.data.pat}' | base64 -d)"

api() {
    local method="$1" path="$2" body="${3:-}"
    local args=(-sS -m 15 -X "$method"
        -H "host: auth.$domain:$idp_port"
        -H "x-zitadel-public-host: auth.$domain"
        -H "authorization: Bearer $pat"
        -H "content-type: application/json")
    [ -n "$body" ] && args+=(-d "$body")
    curl "${args[@]}" "$base$path"
}

for _ in $(seq 1 20); do
    if api GET /management/v1/orgs/me >/dev/null 2>&1; then break; fi
    sleep 1
done

project_id="$(api POST /management/v1/projects/_search \
    '{"queries":[{"nameQuery":{"name":"shubcord","method":"TEXT_QUERY_METHOD_EQUALS"}}]}' \
    | python3 -c 'import json,sys; r=json.load(sys.stdin)["result"]; print(r[0]["id"] if r else "")')"

if [ -z "$project_id" ]; then
    project_id="$(api POST /management/v1/projects '{"name":"shubcord"}' \
        | python3 -c 'import json,sys; print(json.load(sys.stdin)["id"])')"
    echo "created project shubcord: $project_id" >&2
fi

app_body="$(cat <<JSON
{
  "name": "shubcord-web",
  "redirectUris": [
    "$authority/",
    "$authority/auth/callback",
    "http://localhost:5173/",
    "http://localhost:5173/auth/callback"
  ],
  "postLogoutRedirectUris": [
    "$authority/",
    "http://localhost:5173/"
  ],
  "responseTypes": ["OIDC_RESPONSE_TYPE_CODE"],
  "grantTypes": ["OIDC_GRANT_TYPE_AUTHORIZATION_CODE", "OIDC_GRANT_TYPE_REFRESH_TOKEN"],
  "appType": "OIDC_APP_TYPE_WEB",
  "authMethodType": "OIDC_AUTH_METHOD_TYPE_NONE",
  "version": "OIDC_VERSION_1_0",
  "devMode": true,
  "accessTokenType": "OIDC_TOKEN_TYPE_JWT"
}
JSON
)"

app_id="$(api POST "/management/v1/projects/$project_id/apps/_search" \
    '{"queries":[{"nameQuery":{"name":"shubcord-web","method":"TEXT_QUERY_METHOD_EQUALS"}}]}' \
    | python3 -c 'import json,sys; r=json.load(sys.stdin)["result"]; print(r[0]["id"] if r else "")')"

if [ -z "$app_id" ]; then
    result="$(api POST "/management/v1/projects/$project_id/apps/oidc" "$app_body")"
    app_id="$(printf '%s' "$result" | python3 -c 'import json,sys; print(json.load(sys.stdin)["appId"])')"
    echo "created app shubcord-web: $app_id" >&2
else
    api PUT "/management/v1/projects/$project_id/apps/oidc/$app_id" "$app_body" >/dev/null
    echo "updated app shubcord-web: $app_id" >&2
fi

client_id="$(api GET "/management/v1/projects/$project_id/apps/$app_id" \
    | python3 -c 'import json,sys; print(json.load(sys.stdin)["app"]["oidcConfig"]["clientId"])')"

cat <<EOF
auth:
  audience: "$project_id"
  clientId: "$client_id"

# redirect URIs: $authority/, $authority/auth/callback,
#                http://localhost:5173/, http://localhost:5173/auth/callback
EOF
