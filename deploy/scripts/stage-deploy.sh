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

echo "Waiting for SSH on $host..."
for attempt in $(seq 1 60); do
    if ssh "${ssh_options[@]}" -M -fNT -L 127.0.0.1:6443:127.0.0.1:6443 "$host"; then
        break
    fi
    if [ "$attempt" -eq 60 ]; then
        echo "Could not establish the SSH tunnel to stage." >&2
        exit 1
    fi
    sleep 5
done

echo "Waiting for cloud-init on $host..."
timeout 600s ssh "${ssh_options[@]}" "$host" 'cloud-init status --wait >/dev/null 2>&1 || true' || true

echo "Waiting for K3s through the SSH tunnel..."
ready=0
for attempt in $(seq 1 60); do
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

kubectl wait --for=condition=Ready node --all --timeout=300s

repo_root="$(cd "$(dirname "$0")/../.." && pwd)"

if [ "${STAGE_BOOTSTRAP:-0}" = "1" ]; then
    echo "Bootstrapping cluster components and secrets..."
    "$repo_root/deploy/scripts/cluster.sh"
    "$repo_root/deploy/scripts/secrets.sh" stage
fi

if [ -n "${GH_TOKEN:-}" ]; then
    kubectl -n shubcord-stage create secret docker-registry ghcr \
        --docker-server=ghcr.io \
        --docker-username="${GITHUB_ACTOR:?Set GITHUB_ACTOR}" \
        --docker-password="$GH_TOKEN" \
        --dry-run=client -o yaml | kubectl apply -f -
fi

"$repo_root/deploy/scripts/deploy.sh" stage
