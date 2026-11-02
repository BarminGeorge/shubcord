#!/usr/bin/env bash
# Создаёт в ZITADEL проект и OIDC-приложение SPA (redirect URI, PKCE), если их
# ещё нет. Печатает id для deploy.sh (--export) или подсказку для values.
set -euo pipefail

env="${1:?usage: $0 <stage|prod> [--export]}"
mode="${2:-}"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# shellcheck source=idp-lib.sh
. "$root/deploy/scripts/idp-lib.sh"
idp_init "$env"

app_body="$(cat <<JSON
{
  "name": "shubcord-web",
  "redirectUris": [
    "$IDP_AUTHORITY/",
    "$IDP_AUTHORITY/auth/callback",
    "http://localhost:5173/",
    "http://localhost:5173/auth/callback"
  ],
  "postLogoutRedirectUris": [
    "$IDP_AUTHORITY/",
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

project_id="$(idp_api POST /management/v1/projects/_search \
    '{"queries":[{"nameQuery":{"name":"shubcord","method":"TEXT_QUERY_METHOD_EQUALS"}}]}' \
    | idp_python -c 'import json,sys; r=json.load(sys.stdin).get("result",[]); print(r[0]["id"] if r else "")')"

if [ -z "$project_id" ]; then
    project_id="$(idp_api POST /management/v1/projects '{"name":"shubcord"}' \
        | idp_python -c 'import json,sys; print(json.load(sys.stdin)["id"])')"
    echo "created project shubcord: $project_id" >&2
fi

app_id="$(idp_api POST "/management/v1/projects/$project_id/apps/_search" \
    '{"queries":[{"nameQuery":{"name":"shubcord-web","method":"TEXT_QUERY_METHOD_EQUALS"}}]}' \
    | idp_python -c 'import json,sys; r=json.load(sys.stdin).get("result",[]); print(r[0]["id"] if r else "")')"

if [ -z "$app_id" ]; then
    app_id="$(idp_api POST "/management/v1/projects/$project_id/apps/oidc" "$app_body" \
        | idp_python -c 'import json,sys; print(json.load(sys.stdin)["appId"])')"
    echo "created app shubcord-web: $app_id" >&2
else
    idp_api PUT "/management/v1/projects/$project_id/apps/oidc/$app_id" "$app_body" >/dev/null
    echo "updated app shubcord-web: $app_id" >&2
fi

client_id="$(idp_api GET "/management/v1/projects/$project_id/apps/$app_id" \
    | idp_python -c 'import json,sys; print(json.load(sys.stdin)["app"]["oidcConfig"]["clientId"])')"

if [ "$mode" = "--export" ]; then
    printf 'IDP_AUDIENCE=%q\nIDP_CLIENT_ID=%q\n' "$project_id" "$client_id"
else
    cat <<EOF
auth:
  audience: "$project_id"
  clientId: "$client_id"

# redirect URIs: $IDP_AUTHORITY/, $IDP_AUTHORITY/auth/callback,
#                http://localhost:5173/, http://localhost:5173/auth/callback
EOF
fi
