# Deploy

Манифесты k8s: Helm-чарты `deploy/charts/infra` и `deploy/charts/app`, окружения в `deploy/values/<env>.yaml` (ADR-004). Все релизы описаны в `deploy/helmfile.yaml.gotmpl` (ADR-008). Выкатка в CD: [ci-cd.md](ci-cd.md). Логи: [logging.md](logging.md).

## Что в кластере

```mermaid
flowchart LR
  user([браузер]) -->|:80| tsvc

  subgraph traefik[ns traefik]
    tsvc[Service traefik] --> gw[Gateway shubcord]
  end

  subgraph env[ns shubcord-stage / shubcord-prod]
    gw --> rapp[HTTPRoute app] -->|/api| sapp[Service app]
    gw --> rrt[HTTPRoute realtime] -->|/hub| srt[Service realtime]
    gw --> rweb[HTTPRoute web] -->|/| sweb[Service web]
    gw --> iroute[HTTPRoute idp] -->|auth.*| sidp[Service idp]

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
| Secret `postgres` | postgres, app, worker, migrate, postgres-exporter |
| Secret `rabbitmq` | rabbitmq, app, worker, realtime |
| Secret `internal-api` | app, realtime |
| Secret `idp-postgres` | idp-postgres, idp-postgres-exporter |
| Secret `ghcr` | все наши поды (скачать образ) |

| Что | Объект | Почему |
|---|---|---|
| `app`, `worker`, `web`, `idp` | Deployment | нет своих данных, обновление без простоя |
| `realtime` | Deployment, 1 реплика, `Recreate` | ticket в памяти пода (ADR-006) |
| БД и очередь | StatefulSet + PVC | постоянное имя и свой диск |
| конфиг auth, фронта | ConfigMap + `checksum/config` на подах | изменился конфиг, поды перезапустились |
| пароли | Secret | не в git |

Gateway принимает маршруты только из namespace с меткой `shubcord.io/gateway: "true"`. В namespace включён `pod-security: restricted`: поды только не от root. Namespace и метки создаёт `secrets.sh`: Helm ставит релиз в уже существующий namespace.

Сеть закрыта по умолчанию, разрешённые связи в `charts/infra/templates/network.yaml`. Политики работают только с CNI, который их поддерживает: в minikube это Calico (`--cni=calico`).

## Выкатка

`deploy.sh` проверяет секреты и ставит через helmfile два релиза (метка `tier: app`) в namespace окружения:

```mermaid
flowchart LR
  infra[релиз infra<br/>БД, очередь, сеть<br/>--wait] --> migrate[hook pre-upgrade<br/>Job migrate]
  migrate -->|успех| app[релиз app<br/>сервисы, маршруты]
  migrate -->|ошибка| stop([релиз failed,<br/>сервисы не тронуты])
```

Сервисы описаны одним шаблоном `charts/app/templates/services.yaml`, отличия в `services` в `charts/app/values.yaml`. Новый сервис добавляется записью там.

Откат: `helm -n shubcord-<env> rollback app`.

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

На `idp` контракт не распространяется: заглушка в `services`, заменяется чартом выбранного IdP (ADR-003).

## Локальный запуск

Нужны `helmfile` v1 и плагин `helm-diff` (для `helmfile diff`):

```bash
brew install helmfile
helm plugin install https://github.com/databus23/helm-diff --verify=false
```

```bash
make up                # minikube с Calico, Traefik, логи, секреты, выкатка stage
make open              # localhost:8080, держит терминал
make logs              # UI логов localhost:9428/select/vmui
curl stage.shubcord.localhost:8080/api/test
```

`make deploy` перевыкатывает после правок чартов, `make deploy ENV=prod` выкатывает prod. Посмотреть, что изменится в кластере, без выкатки: `helmfile -f deploy/helmfile.yaml.gotmpl -e stage -l tier=app diff`.

## Заглушки

Пока нет образов, вместо сервисов `traefik/whoami`, миграции пропускаются (`placeholders: true` в `charts/app/values.yaml`). Когда образы появятся, поставить `false`. Тег передаёт CD: `IMAGE_TAG=<sha> deploy.sh <env>`, без тега чарт не соберётся, `latest` не уйдёт.

Образы из ghcr приватные, нужен Secret `ghcr` (без него `deploy.sh` не стартует):

```bash
kubectl -n shubcord-stage create secret docker-registry ghcr \
  --docker-server=ghcr.io --docker-username=<github-user> --docker-password=<PAT с read:packages>
```
