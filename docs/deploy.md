# Deploy

Манифесты k8s: plain YAML + Kustomize, `base` и overlay на окружение (ADR-004). Выкатка в CD: [ci-cd.md](ci-cd.md).

```
deploy/
  cluster/   # values Traefik
  base/      # infra/, migrate/, app/
  stage/     # overlay
  prod/      # overlay
  scripts/   # cluster.sh, secrets.sh, deploy.sh
```

## Что в кластере

```mermaid
flowchart LR
  user([браузер]) --> gw

  subgraph traefik[ns traefik]
    gw[Gateway shubcord]
  end

  subgraph env[ns shubcord-stage / shubcord-prod]
    gw -->|"/api"| app
    gw -->|"/hub"| realtime
    gw -->|"/"| web
    gw -->|"auth.*"| idp
    app --> pg[(postgres)]
    app --> mq[(rabbitmq)]
    worker --> pg
    worker --> mq
    realtime --> mq
    idp --> idppg[(idp-postgres)]
  end
```

| Что | Объект | Почему |
|---|---|---|
| `app`, `worker`, `web`, `idp` | Deployment | нет своих данных, обновление без простоя |
| `realtime` | Deployment, 1 реплика, `Recreate` | ticket в памяти пода (ADR-006) |
| БД и очередь | StatefulSet + PVC | постоянное имя и свой диск |
| конфиг IdP, фронта | ConfigMap-генератор | изменился конфиг, поды перезапустились |
| пароли | Secret | не в git |

Gateway принимает маршруты только из namespace с меткой `shubcord.io/gateway: "true"`. В namespace включён `pod-security: restricted`: поды только не от root.

## Выкатка

`deploy.sh` применяет объекты по метке `shubcord.io/phase`:

```mermaid
flowchart LR
  infra[infra<br/>БД, очередь] --> migrate[migrate<br/>Job миграций]
  migrate -->|успех| app[app<br/>сервисы, маршруты]
  migrate -->|ошибка| stop([стоп])
```

## Окружения

| | stage | prod |
|---|---|---|
| домен | `stage.shubcord.localhost` | `shubcord.localhost` |
| IdP | `auth.stage.shubcord.localhost` | `auth.shubcord.localhost` |
| реплики app / worker / web | 1 | 2 |
| диски БД | 1Gi | 5Gi |

## Контракт сервисов

| | |
|---|---|
| порт | 80, не от root (UID 10001), для .NET задан `ASPNETCORE_HTTP_PORTS=80` |
| пробы | `GET /health`, `GET /ready` |
| запись на диск | только `/tmp` |
| env | `ConnectionStrings__Postgres`, `RabbitMq__Host/Username/Password`, `Auth__Authority/Audience/MetadataAddress/RequireHttpsMetadata`, `InternalApi__Key`, `InternalApi__AppUrl` (realtime) |
| очереди | `shubcord-worker`, `shubcord-realtime`, без окружения в имени: у каждого окружения свой RabbitMQ |
| пути | API `/api`, SignalR `/hub`, внутренний API не под `/api`: наружу не маршрутизируется |
| миграции | `/app/efbundle` в образе `app` |
| фронт | конфиг из `/config.js`, nginx пишет pid и temp только в `/tmp` (как nginx-unprivileged) |

На `idp` контракт не распространяется: `idp.yaml` переписывается под выбранный IdP (ADR-003).

## Локальный запуск

```bash
minikube start --cpus=4 --memory=6g
deploy/scripts/cluster.sh
deploy/scripts/secrets.sh stage   # пароли БД, RabbitMQ, ключ внутреннего API
deploy/scripts/deploy.sh stage
kubectl -n traefik port-forward svc/traefik 8080:80
curl stage.shubcord.localhost:8080/api/test
```

## Заглушки

Пока нет образов, вместо сервисов и IdP `traefik/whoami`. Когда появятся, удалить `images` в `base/app/kustomization.yaml`, `images` и `patches` в `base/migrate/kustomization.yaml`.

Образы из ghcr приватные, нужен Secret `ghcr` (без него `deploy.sh` не стартует):

```bash
kubectl -n shubcord-stage create secret docker-registry ghcr \
  --docker-server=ghcr.io --docker-username=<github-user> --docker-password=<PAT с read:packages>
```
