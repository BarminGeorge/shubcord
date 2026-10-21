# Deploy

Манифесты k8s в `deploy/`: plain YAML + Kustomize, `base` и overlay на окружение (ADR-004). Как это выкатывает CD, см. [ci-cd.md](ci-cd.md).

```
deploy/
  cluster/   # values Traefik, ставится один раз на кластер
  base/      # общие манифесты
    infra/   #   Postgres, Postgres IdP, RabbitMQ
    migrate/ #   Job миграций
    app/     #   сервисы, маршруты, конфиги
  stage/     # overlay: namespace, домен
  prod/      # overlay: namespace, домен, реплики, диски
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

Gateway принимает `HTTPRoute` только из namespace с меткой `shubcord.io/gateway: "true"`, чтобы маршрут из чужого namespace не перехватил трафик.

| Что | Объект | Почему так |
|---|---|---|
| `app`, `worker`, `web`, `idp` | Deployment | без своих данных, обновляются без простоя |
| `realtime` | Deployment, 1 реплика, `Recreate` | ticket в памяти пода (ADR-006) |
| `postgres`, `idp-postgres`, `rabbitmq` | StatefulSet + PVC | постоянное имя и свой диск |
| маршруты | HTTPRoute | путь как есть, без обрезки префикса |
| адрес IdP для сервисов | ConfigMap `auth` | генератор: изменился конфиг, поды перезапустились |
| конфиг фронта | ConfigMap `web-config` → `/config.js` | образ `web` один на stage и prod |
| пароли | Secret | не в git, создаются в кластере |
| миграции | Job | разовая задача, отдельная фаза |

Namespace с `pod-security.kubernetes.io/enforce: restricted`: под от root или с лишними правами не запустится.

## Выкатка по фазам

У каждого объекта метка `shubcord.io/phase`, `deploy.sh` применяет фазы по очереди.

```mermaid
flowchart LR
  infra[infra<br/>namespace, БД, очередь] --> migrate[migrate<br/>Job миграций]
  migrate -->|успех| app[app<br/>сервисы, маршруты]
  migrate -->|ошибка| stop([стоп, сервисы не тронуты])
```

Job нельзя изменить, поэтому перед фазой `migrate` старый удаляется.

## Окружения

| | stage | prod |
|---|---|---|
| namespace | `shubcord-stage` | `shubcord-prod` |
| домен | `stage.shubcord.localhost` | `shubcord.localhost` |
| IdP | `auth.stage.shubcord.localhost` | `auth.shubcord.localhost` |
| реплики app / worker / web | 1 | 2 |
| диски БД | 1Gi | 5Gi |

Домены временные, пока не решено, куда деплоим. Размер диска StatefulSet после создания не меняется, поэтому задан сразу.

## Контракт сервисов

Манифесты ждут от образов:

| | |
|---|---|
| порт | 80, процесс не от root |
| liveness / readiness | `GET /health`, `GET /ready` → 200 |
| запись на диск | только `/tmp` |
| БД | env `ConnectionStrings__Postgres` |
| RabbitMQ | env `RabbitMq__Host`, `RabbitMq__Username`, `RabbitMq__Password` |
| IdP | env `Auth__Authority`, `Auth__Audience` (`app`, `realtime`) |
| API | пути с `/api`, SignalR с `/hub` |
| миграции | в образе `app` есть `/app/efbundle` (`dotnet ef migrations bundle`) |
| фронт | читает конфиг из `/config.js`, раздаёт `/usr/share/nginx/html` |

## Локальный запуск

minikube, Helm. Адреса `*.localhost` резолвятся в 127.0.0.1 сами.

```bash
minikube start --cpus=4 --memory=6g
deploy/scripts/cluster.sh          # CRD Gateway API + Traefik
deploy/scripts/secrets.sh stage    # случайные пароли, существующие не трогает
deploy/scripts/deploy.sh stage
kubectl -n traefik port-forward svc/traefik 8080:80
curl stage.shubcord.localhost:8080/api/test
```

`secrets.sh` не перезаписывает Secret: Postgres и RabbitMQ запоминают пароль при первом старте.

## Заглушки

Образов сервисов пока нет, вместо них `traefik/whoami`, вместо IdP тоже. Когда появятся образы, удалить:

- `images` в `deploy/base/app/kustomization.yaml`;
- `images` и `patches` в `deploy/base/migrate/kustomization.yaml`;
- образ `idp` заменить на выбранный IdP и добавить ему env.

## Открытые вопросы

- IdP не выбран (ADR-003). Локально `auth.*.localhost` внутри пода указывает на сам под, сервисы не достанут JWKS. Решаем вместе с выбором IdP.
- WebSocket через `/hub` не проверен: у заглушки нет WebSocket на этом пути.
- Ресурсы для prod подбираем по метрикам, сейчас одинаковые.
- Домены stage и prod.
