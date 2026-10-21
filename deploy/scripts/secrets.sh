#!/usr/bin/env bash
# Создаёт Secret окружения со случайными паролями. Для локального запуска.
# Существующие Secret не трогает: Postgres и RabbitMQ запоминают пароль при первом старте,
# и новый пароль в Secret отрезал бы сервисы от уже созданной базы.
# Usage: deploy/scripts/secrets.sh stage|prod
set -euo pipefail

env="${1:?usage: $0 stage|prod}"
ns="shubcord-$env"

kubectl get namespace "$ns" >/dev/null 2>&1 || kubectl create namespace "$ns"

for name in postgres idp-postgres rabbitmq; do
  if kubectl -n "$ns" get secret "$name" >/dev/null 2>&1; then
    echo "secret/$name exists, skipped"
  else
    kubectl -n "$ns" create secret generic "$name" --from-literal=password="$(openssl rand -hex 16)"
  fi
done
