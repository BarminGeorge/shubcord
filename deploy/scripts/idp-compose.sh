#!/usr/bin/env bash
set -euo pipefail

. ./idp-lib.sh
idp_init stage

login_token=/idp-login/login.pat
if [ ! -s "$login_token" ]; then
    login_user="$(idp_api POST /management/v1/users/_search \
        '{"queries":[{"userNameQuery":{"userName":"compose-login","method":"TEXT_QUERY_METHOD_EQUALS"}}]}' \
        | idp_python -c 'import json,sys; print(next((u["id"] for u in json.load(sys.stdin).get("result", [])), ""))')"
    if [ -z "$login_user" ]; then
        login_user="$(idp_api POST /management/v1/users/machine \
            '{"userName":"compose-login","name":"Compose Login V2"}' \
            | idp_python -c 'import json,sys; print(json.load(sys.stdin)["userId"])')"
    fi

    login_role="$(idp_api POST /admin/v1/members/_search '{}' \
        | idp_python -c 'import json,sys; print(any(u["userId"] == sys.argv[1] and "IAM_LOGIN_CLIENT" in u["roles"] for u in json.load(sys.stdin).get("result", [])))' "$login_user")"
    if [ "$login_role" != True ]; then
        idp_api POST /admin/v1/members "{\"userId\":\"$login_user\",\"roles\":[\"IAM_LOGIN_CLIENT\"]}" >/dev/null
    fi

    token="$(idp_api POST "/management/v1/users/$login_user/pats" '{"expirationDate":"2099-01-01T00:00:00Z"}' \
        | idp_python -c 'import json,sys; print(json.load(sys.stdin)["token"])')"
    (umask 077; printf '%s' "$token" > "$login_token.tmp")
    chown 1001:1001 "$login_token.tmp"
    mv "$login_token.tmp" "$login_token"
fi

idp_api_update PUT /v2/features/instance \
    "{\"loginV2\":{\"required\":true,\"baseUri\":\"$IDP_AUTHORITY/ui/v2/login/\"}}"

setup_out="$(bash idp-setup.sh stage --export)"
eval "$setup_out"

IDP_GITHUB_ID=""
idp_github_creds stage
if [ -n "$IDP_GH_CLIENT_ID" ] || [ -n "$IDP_GH_CLIENT_SECRET" ]; then
    github_out="$(bash idp-github.sh stage)"
    eval "$github_out"
    IDP_ACTIONS_ENDPOINT=http://idp-actions:8090/call bash idp-actions.sh stage
fi

idp_python - "$IDP_AUTHORITY" "$IDP_CLIENT_ID" "$IDP_AUDIENCE" "$IDP_GITHUB_ID" <<'PY'
import json
import sys
from pathlib import Path

authority, client_id, audience, github_id = sys.argv[1:]
config = {
    'authority': authority,
    'clientId': client_id,
    'projectId': audience,
    'githubIdpId': github_id,
}
out = Path('/idp-config')
for name, content in {
    'config.js': f'window.SHUBCORD_CONFIG = {json.dumps(config)};\n',
    'auth.env': f'Auth__Audience={audience}\n',
    'github-idp-id': github_id,
}.items():
    pending = out / f'{name}.tmp'
    pending.write_text(content, encoding='utf-8')
    pending.replace(out / name)
PY
