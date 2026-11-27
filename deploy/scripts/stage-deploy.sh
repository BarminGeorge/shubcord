#!/usr/bin/env bash
set -euo pipefail

: "${STAGE_DOMAIN:?Set STAGE_DOMAIN in the stage environment}"
: "${SSH_PRIVATE_KEY:?Set SSH_PRIVATE_KEY in the stage environment}"
: "${SSH_KNOWN_HOSTS:?Set SSH_KNOWN_HOSTS in the stage environment}"

host="shubcord@$STAGE_DOMAIN"
umask 077
temp="$(mktemp -d "$RUNNER_TEMP/stage-ssh.XXXXXX")"
export KUBECONFIG="$temp/kubeconfig"
ssh_options=(
    -o BatchMode=yes
    -o ConnectTimeout=5
    -o ExitOnForwardFailure=yes
    -o IdentitiesOnly=yes
    -o StrictHostKeyChecking=yes
    -o "UserKnownHostsFile=$temp/known_hosts"
    -i "$temp/key"
    -S "$temp/socket"
)
cleanup() {
    if [ -S "$temp/socket" ]; then
        ssh "${ssh_options[@]}" -O exit "$host" >/dev/null 2>&1 || true
    fi
    rm -f "$temp/socket" "$temp/key" "$temp/known_hosts" "$KUBECONFIG"
    rmdir "$temp"
}
trap cleanup EXIT

printf '%s\n' "$SSH_PRIVATE_KEY" > "$temp/key"
printf '%s\n' "$SSH_KNOWN_HOSTS" > "$temp/known_hosts"
unset SSH_PRIVATE_KEY

for attempt in $(seq 1 15); do
    if ssh "${ssh_options[@]}" -M -fNT -L 127.0.0.1:6443:127.0.0.1:6443 "$host"; then
        break
    fi
    if [ "$attempt" -eq 15 ]; then
        echo "Could not establish the SSH tunnel to stage." >&2
        exit 1
    fi
    sleep 5
done

ready=0
for attempt in $(seq 1 15); do
    if timeout 10s ssh "${ssh_options[@]}" "$host" 'sudo -n cat /etc/rancher/k3s/k3s.yaml' > "$KUBECONFIG" \
        && [ "$(kubectl config view --minify -o jsonpath='{.clusters[0].cluster.server}')" = 'https://127.0.0.1:6443' ] \
        && kubectl --request-timeout=5s get --raw=/readyz >/dev/null; then
        ready=1
        break
    fi
    sleep 5
done
if [ "$ready" -ne 1 ]; then
    echo "K3s did not become ready through the SSH tunnel." >&2
    exit 1
fi

repo_root="$(cd "$(dirname "$0")/../.." && pwd)"
"$repo_root/deploy/scripts/deploy.sh" stage
