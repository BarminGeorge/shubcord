#!/usr/bin/env bash
set -euo pipefail

env="${1:-stage}"
root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
scripts="$root/deploy/scripts"

# shellcheck source=idp-lib.sh
. "$scripts/idp-lib.sh"
idp_init "$env"

project_search_json="$(idp_api POST /management/v1/projects/_search '{}')"
project_id="$(printf '%s' "$project_search_json" | idp_python -c '
import json, sys
data = json.load(sys.stdin)
for p in data.get("result", []):
    if p.get("name") == "shubcord":
        print(p.get("id", ""))
        break
')"

if [ -z "$project_id" ]; then
    echo "project '\''shubcord'\'' not found in IdP ($env)" >&2
    exit 1
fi

app_search_json="$(idp_api POST "/management/v1/projects/$project_id/apps/_search" '{}')"
app_id="$(printf '%s' "$app_search_json" | idp_python -c '
import json, sys
data = json.load(sys.stdin)
for a in data.get("result", []):
    if a.get("name") == "shubcord-web":
        print(a.get("id", ""))
        break
')"

if [ -z "$app_id" ]; then
    echo "app '\''shubcord-web'\'' not found in project $project_id ($env)" >&2
    exit 1
fi

app_json="$(idp_api GET "/management/v1/projects/$project_id/apps/$app_id")"
client_id="$(printf '%s' "$app_json" | idp_python -c '
import json, sys
data = json.load(sys.stdin)
app = data.get("app", {})
print(app.get("oidcConfig", {}).get("clientId", ""))
')"

if [ -z "$client_id" ]; then
    echo "clientId not found for app $app_id ($env)" >&2
    exit 1
fi

idp_search_json="$(idp_api POST /admin/v1/idps/templates/_search '{}')"
github_idp_id="$(printf '%s' "$idp_search_json" | idp_python -c '
import json, sys
data = json.load(sys.stdin)
providers = [p for p in data.get("result", []) if p.get("type") == "PROVIDER_TYPE_GITHUB"]
if not providers:
    sys.exit(2)
print(providers[0].get("id", ""))
')"

if [ -z "$github_idp_id" ]; then
    echo "GitHub IdP provider not found in IdP ($env)" >&2
    exit 1
fi

domain="$(sed -n 's/^domain: *//p' "$root/deploy/values/$env.yaml" | tr -d '\r' | head -1)"
idp_port="$(sed -n 's/^idpPort: *//p' "$root/deploy/charts/app/values.yaml" | tr -d '\r' | head -1)"
idp_sync_frontend_env "$root" "http://auth.$domain:$idp_port" "$client_id" "$project_id" "$github_idp_id"
