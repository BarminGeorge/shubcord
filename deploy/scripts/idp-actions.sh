#!/usr/bin/env bash
set -euo pipefail

env="${1:?usage: $0 <stage|prod>}"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# shellcheck source=idp-lib.sh
. "$root/deploy/scripts/idp-lib.sh"
idp_init "$env"

target_name="shubcord-github-profile"
endpoint="${IDP_ACTIONS_ENDPOINT:-http://idp-actions/call}"
method="/zitadel.user.v2.UserService/RetrieveIdentityProviderIntent"

targets="$(idp_api POST /v2/actions/targets/search '{}')"
target_id="$(printf '%s' "$targets" | idp_python -c '
import json, sys
name = sys.argv[1]
for target in json.load(sys.stdin).get("targets", []):
    if target.get("name") == name:
        print(target.get("id", ""))
        break
' "$target_name")"

body="$(idp_python - "$target_name" "$endpoint" <<'PY'
import json, sys
print(json.dumps({
    "name": sys.argv[1],
    "restCall": {"interruptOnError": False},
    "endpoint": sys.argv[2],
    "timeout": "10s",
    "payloadType": "PAYLOAD_TYPE_JSON",
}))
PY
)"

if [ -z "$target_id" ]; then
    target_id="$(idp_api POST /v2/actions/targets "$body" \
        | idp_python -c 'import json,sys; print(json.load(sys.stdin)["id"])')"
    echo "created actions target: $target_id" >&2
else
    update_body="$(printf '%s' "$body" \
        | idp_python -c 'import json,sys; b=json.load(sys.stdin); b["id"]=sys.argv[1]; print(json.dumps(b))' "$target_id")"
    idp_api_update POST "/v2/actions/targets/$target_id" "$update_body" >/dev/null
    echo "updated actions target: $target_id" >&2
fi

execution="$(idp_python - "$target_id" "$method" <<'PY'
import json, sys
print(json.dumps({
    "condition": {"response": {"method": sys.argv[2]}},
    "targets": [sys.argv[1]],
}))
PY
)"

idp_api_update PUT /v2/actions/executions "$execution" >/dev/null
echo "execution set: response $method -> $target_id" >&2
