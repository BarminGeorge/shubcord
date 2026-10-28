# Deploy

Манифесты k8s: plain YAML + Kustomize, `base` и overlay на окружение (ADR-004). Выкатка в CD: [ci-cd.md](ci-cd.md).
## Что в кластере

```mermaid
flowchart LR
  user([браузер]) -->|:80| tsvc

  subgraph traefik[ns traefik]
    tsvc[Service traefik] --> gw[Gateway shubcord]
  end

  subgraph env[ns shubcord-stage / shubcord-prod]
    gw --> route[HTTPRoute shubcord]
    gw --> iroute[HTTPRoute idp]

    route -->|/api| sapp[Service app]
    route -->|/hub| srt[Service realtime]
    route -->|/| sweb[Service web]
    iroute -->|auth.*| sidp[Service idp]

    sapp --> dapp[Deployment app]
    srt --> drt[Deployment realtime]
    sweb --> dweb[Deployment web]
    sidp --> didp[Deployment idp]
    dworker[Deployment worker]

    dapp & dworker & job[Job migrate] --> spg[Service postgres]
    dapp & dworker & drt --> smq[Service rabbitmq]
    drt -->|internal API| sapp
    didp --> sidppg[Service idp-postgres]

    spg --> stpg[StatefulSet postgres] --> pvcpg[(PVC)]
    smq --> stmq[StatefulSet rabbitmq] --> pvcmq[(PVC)]
    sidppg --> stidppg[StatefulSet idp-postgres] --> pvcidppg[(PVC)]
  end
```

Конфиг и пароли подключаются к подам через env:

| Объект | Кто читает |
|---|---|
| ConfigMap `auth` | app, realtime |
| ConfigMap `web-config` | web (`/config.js`) |
| Secret `postgres` | postgres, app, worker, migrate |
| Secret `rabbitmq` | rabbitmq, app, worker, realtime |
| Secret `internal-api` | app, realtime |
| Secret `idp-postgres` | idp-postgres |
| Secret `ghcr` | все наши поды (скачать образ) |

| Что | Объект | Почему |
|---|---|---|
| `app`, `worker`, `web`, `idp` | Deployment | нет своих данных, обновление без простоя |
| `realtime` | Deployment, 1 реплика, `Recreate` | ticket в памяти пода (ADR-006) |
| БД и очередь | StatefulSet + PVC | постоянное имя и свой диск |
| конфиг IdP, фронта | ConfigMap-генератор | изменился конфиг, поды перезапустились |
| пароли | Secret | не в git |

Gateway принимает маршруты только из namespace с меткой `shubcord.io/gateway: "true"`. В namespace включён `pod-security: restricted`: поды только не от root.

Сеть закрыта по умолчанию, разрешённые связи в `base/infra/network.yaml`. Политики работают только с CNI, который их поддерживает: в minikube это Calico (`--cni=calico`).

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
make up                # minikube с Calico, Traefik, секреты, выкатка stage
make open              # localhost:8080, держит терминал
curl stage.shubcord.localhost:8080/api/test
```

`make deploy` перевыкатывает после правок манифестов, `make deploy ENV=prod` выкатывает prod.

## Заглушки

Пока нет образов, вместо сервисов и IdP `traefik/whoami`. Когда появятся, в `images` в `base/app/kustomization.yaml` и `base/migrate/kustomization.yaml` убрать `newName` и `newTag` (тег `<sha>` ставит CD), `patches` в `base/migrate/kustomization.yaml` удалить. Без `images` образ уйдёт как `latest`.

Образы из ghcr приватные, нужен Secret `ghcr` (без него `deploy.sh` не стартует):

```bash
kubectl -n shubcord-stage create secret docker-registry ghcr \
  --docker-server=ghcr.io --docker-username=<github-user> --docker-password=<PAT с read:packages>
```
