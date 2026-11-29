#!/usr/bin/env bash
set -euo pipefail

ENV="${1:-stage}"
NAME="traces-check-$(date +%s)"
IMAGE="ghcr.io/open-telemetry/opentelemetry-collector-contrib/telemetrygen:v0.140.0"

overrides=$(cat <<JSON
{
  "metadata": {"labels": {"app.kubernetes.io/name": "worker"}},
  "spec": {
    "securityContext": {"runAsNonRoot": true, "runAsUser": 10001, "seccompProfile": {"type": "RuntimeDefault"}},
    "containers": [{
      "name": "$NAME",
      "image": "$IMAGE",
      "args": ["traces",
        "--otlp-endpoint", "victoria-traces.monitoring:10428",
        "--otlp-http", "--otlp-insecure",
        "--otlp-http-url-path", "/insert/opentelemetry/v1/traces",
        "--traces", "10", "--child-spans", "3",
        "--service", "$NAME"],
      "securityContext": {"allowPrivilegeEscalation": false, "capabilities": {"drop": ["ALL"]}}
    }]
  }
}
JSON
)

kubectl -n "shubcord-$ENV" run "$NAME" --rm -i --restart=Never --quiet \
  --image="$IMAGE" --overrides="$overrides" >/dev/null

if ! kubectl -n monitoring run "$NAME" --rm -i --restart=Never --quiet \
  --image=curlimages/curl:8.11.1 --command -- sh -c "
    for i in \$(seq 1 15); do
      curl -sf http://victoria-traces:10428/select/jaeger/api/services | grep -q '$NAME' && exit 0
      sleep 2
    done
    exit 1"; then
  echo "трассы $NAME не дошли до VictoriaTraces: проверь NetworkPolicy traces-to-monitoring" >&2
  exit 1
fi

echo "трассы дошли: Grafana → Explore → VictoriaTraces → Search, сервис $NAME"
