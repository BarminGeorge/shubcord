#!/usr/bin/env bash
# Подключает GitHub как внешний identity provider ZITADEL и разрешает вход
# через него. Нужны GITHUB_IDP_CLIENT_ID_<ENV> и GITHUB_IDP_CLIENT_SECRET_<ENV>
# (отдельный GitHub OAuth App на каждое окружение).
set -euo pipefail

env="${1:?usage: $0 <stage|prod>}"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# shellcheck source=idp-lib.sh
. "$root/deploy/scripts/idp-lib.sh"

if [ -f "$root/deploy/.env" ]; then
    set -a
    # shellcheck disable=SC1091
    . "$root/deploy/.env"
    set +a
fi

idp_github_creds "$env"
GITHUB_IDP_CLIENT_ID="$IDP_GH_CLIENT_ID"
GITHUB_IDP_CLIENT_SECRET="$IDP_GH_CLIENT_SECRET"

: "${GITHUB_IDP_CLIENT_ID:?set $IDP_GH_ID_VAR (GitHub OAuth App client id)}"
: "${GITHUB_IDP_CLIENT_SECRET:?set $IDP_GH_SECRET_VAR (GitHub OAuth App secret)}"

idp_init "$env"

callback="$IDP_AUTHORITY/idps/callback"
body="$(idp_python - "$GITHUB_IDP_CLIENT_ID" "$GITHUB_IDP_CLIENT_SECRET" <<'PY'
import json, sys
print(json.dumps({
    "name": "GitHub",
    "clientId": sys.argv[1],
    "clientSecret": sys.argv[2],
    "scopes": ["user:email"],
}))
PY
)"

idp_id="$(idp_api POST /admin/v1/idps/templates/_search '{}' \
    | idp_python -c 'import json,sys
r=[p for p in json.load(sys.stdin).get("result",[]) if p.get("type")=="PROVIDER_TYPE_GITHUB"]
print(r[0]["id"] if r else "")')"

if [ -z "$idp_id" ]; then
    idp_id="$(idp_api POST /admin/v1/idps/github "$body" \
        | idp_python -c 'import json,sys; print(json.load(sys.stdin)["id"])')"
    echo "created GitHub provider: $idp_id" >&2
else
    idp_api PUT "/admin/v1/idps/github/$idp_id" "$body" >/dev/null
    echo "updated GitHub provider: $idp_id" >&2
fi

policy_body="$(idp_api GET /admin/v1/policies/login | idp_python -c '
import json, sys
p = json.load(sys.stdin)["policy"]
p.pop("details", None)
p.pop("isDefault", None)
# служебный админ входит по паролю, регистрация и локальные пароли для пользователей не нужны
p["allowUsernamePassword"] = True
p["allowRegister"] = False
p["allowExternalIdp"] = True
print(json.dumps(p))')"
idp_api PUT /admin/v1/policies/login "$policy_body" >/dev/null
echo "login policy: only external IdP for users, registration off" >&2

linked="$(idp_api POST /admin/v1/policies/login/idps/_search '{"queries":[]}' \
    | idp_python -c 'import json,sys
r=[l for l in json.load(sys.stdin).get("result",[]) if l.get("idpId")==sys.argv[1]]
print("yes" if r else "")' "$idp_id")"

if [ -z "$linked" ]; then
    idp_api POST /admin/v1/policies/login/idps "{\"idpId\":\"$idp_id\"}" >/dev/null
    echo "linked GitHub to login policy" >&2
fi

cat <<EOF
# GitHub OAuth App callback URL:
$callback
EOF
