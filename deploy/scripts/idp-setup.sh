#!/usr/bin/env bash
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
    "$IDP_WEB/",
    "$IDP_WEB/auth/callback",
    "http://localhost:5173/",
    "http://localhost:5173/auth/callback",
    "http://localhost:8080/",
    "http://localhost:8080/auth/callback",
    "http://localhost:4173/",
    "http://localhost:4173/auth/callback"
  ],
  "postLogoutRedirectUris": [
    "$IDP_WEB/",
    "http://localhost:5173/",
    "http://localhost:8080/",
    "http://localhost:4173/"
  ],
  "responseTypes": ["OIDC_RESPONSE_TYPE_CODE"],
  "grantTypes": ["OIDC_GRANT_TYPE_AUTHORIZATION_CODE", "OIDC_GRANT_TYPE_REFRESH_TOKEN"],
  "appType": "OIDC_APP_TYPE_WEB",
  "authMethodType": "OIDC_AUTH_METHOD_TYPE_NONE",
  "version": "OIDC_VERSION_1_0",
  "devMode": true,
  "accessTokenType": "OIDC_TOKEN_TYPE_JWT",
  "idTokenUserinfoAssertion": true
}
JSON
)"
if [ "$IDP_SCHEME" = https ]; then
    app_body="$(printf '%s' "$app_body" | idp_python -c '
import json, sys
body = json.load(sys.stdin)
for key in ("redirectUris", "postLogoutRedirectUris"):
    body[key] = [uri for uri in body[key] if uri.startswith("https://")]
body["devMode"] = False
print(json.dumps(body))
')"
fi

project_id="$(idp_api POST /management/v1/projects/_search '{}' \
    | idp_python -c 'import json,sys
for p in json.load(sys.stdin).get("result", []):
    if p.get("name") == "shubcord":
        print(p.get("id", ""))
        break
')"

if [ -z "$project_id" ]; then
    project_id="$(idp_api POST /management/v1/projects '{"name":"shubcord"}' \
        | idp_python -c 'import json,sys; print(json.load(sys.stdin)["id"])')"
    echo "created project shubcord: $project_id" >&2
fi

app_id="$(idp_api POST "/management/v1/projects/$project_id/apps/_search" '{}' \
    | idp_python -c 'import json,sys
for a in json.load(sys.stdin).get("result", []):
    if a.get("name") == "shubcord-web":
        print(a.get("id", ""))
        break
')"

if [ -z "$app_id" ]; then
    app_id="$(idp_api POST "/management/v1/projects/$project_id/apps/oidc" "$app_body" \
        | idp_python -c 'import json,sys; print(json.load(sys.stdin)["appId"])')"
    echo "created app shubcord-web: $app_id" >&2
else
    app_config_body="$(printf '%s' "$app_body" \
        | idp_python -c 'import json,sys; b=json.load(sys.stdin); b.pop("name", None); print(json.dumps(b))')"
    idp_api_update PUT "/management/v1/projects/$project_id/apps/$app_id/oidc_config" "$app_config_body" >/dev/null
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

# redirect URIs: $IDP_WEB/, $IDP_WEB/auth/callback,
#                http://localhost:5173/..., http://localhost:8080/..., http://localhost:4173/...
EOF
fi
