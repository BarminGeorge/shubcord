# Deploy

Манифесты k8s: Helm-чарты `deploy/charts/infra` и `deploy/charts/app`, IdP — официальный чарт отдельным релизом (ADR-007). Окружения в `deploy/values/<env>.yaml` (ADR-004). Все релизы описаны в `deploy/helmfile.yaml.gotmpl` (ADR-008). Выкатка в CD: [ci-cd.md](ci-cd.md). Логи: [logging.md](logging.md).

## Что в кластере

```mermaid
flowchart LR
  user([браузер]) -->|:8000| tsvc

  subgraph traefik[ns traefik]
    tsvc[Service traefik] --> gw[Gateway shubcord]
  end

  subgraph env[ns shubcord-stage / shubcord-prod]
    gw --> rapp[HTTPRoute app] -->|/api| sapp[Service app]
    gw --> rrt[HTTPRoute realtime] -->|/hub| srt[Service realtime]
    gw --> rweb[HTTPRoute web] -->|/| sweb[Service web]
    gw --> iroute[HTTPRoute idp-zitadel] -->|auth.* /| szt[Service idp-zitadel]
    gw --> lroute[HTTPRoute idp-zitadel-login] -->|auth.* /ui/v2/login| slt[Service idp-zitadel-login]
    szt -->|Actions V2| sactions[Service idp-actions]

    sapp --> dapp[Deployment app]
    sactions --> dactions[Deployment idp-actions]
    srt --> drt[Deployment realtime]
    sweb --> dweb[Deployment web]
    dworker[Deployment worker]
    jinit[Jobs init/setup]

    dapp & dworker & job[Job migrate] & jw[Job migrate-worker] --> spg[Service postgres]
    dapp & dworker & drt & jw --> smq[Service rabbitmq]
    drt -->|internal API| sapp
    szt & dlt[Deployment idp-zitadel-login] & jinit --> sidppg[Service idp-postgres]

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
| Secret `postgres` | postgres, app, worker, migrate, migrate-worker, postgres-exporter |
| Secret `rabbitmq` | rabbitmq, app, worker, realtime, migrate-worker |
| Secret `internal-api` | app, realtime |
| Secret `idp-postgres` | idp (ZITADEL), idp-postgres-exporter |
| Secret `zitadel` | idp: masterkey шифрования, пароль админа `admin@zitadel.<ExternalDomain>` |
| Secret `ghcr` | все наши поды (скачать образ) |

Masterkey ZITADEL шифрует данные в его БД. Он генерируется один раз
(`secrets.sh`), создаёт секрет и **должен оставаться прежним навсегда**:
смена — потеря пользователей и сессий. Значения секрета сразу после
создания переносятся в менеджер секретов.

| Что | Объект | Почему |
|---|---|---|
| `app`, `worker`, `web` | Deployment | нет своих данных, обновление без простоя |
| `realtime` | Deployment, 1 реплика, `Recreate` | ticket в памяти пода (ADR-006) |
| БД и очередь | StatefulSet + PVC | постоянное имя и свой диск |
| конфиг auth, фронта | ConfigMap + `checksum/config` на подах | изменился конфиг, поды перезапустились |
| пароли | Secret | не в git |

Zitadel и login — поды официального чарта (`app.kubernetes.io/name: zitadel`
и `zitadel-login`): NetworkPolicies и маршруты видят их по этим лейблам.

Gateway принимает маршруты только из namespace с меткой `shubcord.io/gateway: "true"`. В namespace включён `pod-security: restricted`: поды только не от root. Namespace и метки создаёт `secrets.sh`: Helm ставит релиз в уже существующий namespace.

Сеть закрыта по умолчанию, разрешённые связи в `charts/infra/templates/network.yaml`. Политики работают только с CNI, который их поддерживает: в minikube это Calico (`--cni=calico`). `auth.<домен>` из подов резолвится через CoreDNS rewrite на сервис `traefik:8000`: так `JwtBearer` скачивает discovery и JWKS по публичному issuer'у.

## Выкатка

`deploy.sh` проверяет секреты и ставит через helmfile три релиза (метка `tier: app`) в namespace окружения:

```mermaid
flowchart LR
  infra[релиз infra<br/>БД, очередь, сеть<br/>--wait<br/>needs: infra] --> idp[релиз idp<br/>официальный чарт zitadel<br/>init/setup джобы]
  idp --> migrate[hook pre-upgrade<br/>Job migrate]
  migrate -->|успех| migrateWorker[hook pre-upgrade<br/>Job migrate-worker]
  migrateWorker -->|успех| app[релиз app<br/>сервисы, маршруты]
  migrate -->|ошибка| stop([релиз failed,<br/>сервисы не тронуты])
  migrateWorker -->|ошибка| stop
```

Сервисы описаны одним шаблоном `charts/app/templates/services.yaml`, отличия в `services` в `charts/app/values.yaml`. Новый сервис добавляется записью там. Значения релиза idp: общие в `deploy/zitadel/values.yaml`, окружение в `deploy/values/<env>.yaml` (`zitadel.configmapConfig.ExternalDomain`). Версия чарта pinned в `helmfile.yaml.gotmpl`.

Откат: `helm -n shubcord-<env> rollback <релиз>`.

## Настройка IdP

Устройство ZITADEL, консоль, секреты и типовые задачи — [auth/zitadel.md](auth/zitadel.md). `deploy.sh` настраивает IdP сам, руками ничего заводить не нужно:

1. ставит `infra` и `idp`;
2. `idp-setup.sh` находит или создаёт проект `shubcord` и OIDC-приложение `shubcord-web` через Management API (PAT из Secret `iam-admin-pat` создаёт чарт);
3. если заданы `GITHUB_IDP_CLIENT_ID_<ENV>`/`GITHUB_IDP_CLIENT_SECRET_<ENV>` (`STAGE`/`PROD`), `idp-github.sh` добавляет или обновляет GitHub-провайдера и включает вход через него;
4. передаёт id проекта (`Auth__Audience`), `clientId` и id GitHub-провайдера (`auth.githubIdpId`) в релиз `app` через переменные окружения;
5. `idp-actions.sh` регистрирует Actions V2 target `shubcord-github-profile` на сервис `idp-actions` и execution для `RetrieveIdentityProviderIntent`. Сервис подставляет имя и фамилию из профиля GitHub при первой регистрации.

Приложение — публичный SPA-клиент: Authorization Code + PKCE (`authMethodType` NONE), refresh token, JWT access token, `devMode` для HTTP-редиректов. Redirect URI — адрес SPA (`http://<домен окружения>:8000`), а не IdP: `http://<домен окружения>:8000/`, `http://<домен окружения>:8000/auth/callback`, `http://localhost:5173/...`, `http://localhost:8080/...` и `http://localhost:4173/...` (preview).

Свой экран входа SPA читает `authority`, `clientId`, `projectId` и `githubIdpId` из `/config.js`. Чтобы экран ZITADEL не появлялся, SPA добавляет в authorization request scope `urn:zitadel:iam:org:idp:id:{githubIdpId}`: ZITADEL сразу перенаправляет в GitHub, а `idp-actions` избавляет от формы «Complete your data». Если id провайдера не задан (GitHub не настроен), вход остаётся рабочим, но покажет hosted login ZITADEL.

Один шаг остаётся вне кластера: на каждое окружение создаётся свой GitHub OAuth App в настройках GitHub, callback URL — `<auth-адрес окружения>/idps/callback` (`idp-github.sh` печатает точный адрес). Client ID/secret кладутся в `deploy/.env` или в secrets CI с суффиксом окружения (`..._STAGE`, `..._PROD`).

Скрипты идемпотентны: находят существующие объекты и обновляют настройки, поэтому повторный `make deploy` безопасен. Посмотреть id без выкатки: `./deploy/scripts/idp-setup.sh stage` (без `--export` печатает готовый блок values). Синхронизировать параметры в `frontend/shubcord/.env` для локальной разработки: `make sync-env ENV=stage` (или `./deploy/scripts/idp-sync-env.sh stage`).

В ZITADEL `aud` не содержит проект по умолчанию: SPA запрашивает scope `urn:zitadel:iam:org:project:id:{projectId}:aud` (см. `docs/auth/api.md`). Id ZITADEL-объектов уникальны для каждого инстанса, поэтому в git их не храним: `deploy.sh` получает их из живого IdP.

## Секреты

| Что | Локально | CI/CD |
|---|---|---|
| пароли БД, RabbitMQ, `InternalApi__Key`, masterkey и пароль админа ZITADEL | генерирует `secrets.sh` при первом запуске и хранит в кластере | те же скрипты; значения бэкапятся в менеджер секретов |
| GitHub OAuth App (`GITHUB_IDP_CLIENT_ID_STAGE`/`..._SECRET_STAGE`, `..._PROD`) | `deploy/.env` (в `.gitignore`, шаблон — `deploy/.env.example`) | GitHub Environment secrets: в stage — `IDP_GITHUB_CLIENT_ID_STAGE`/`IDP_GITHUB_CLIENT_SECRET_STAGE`, в prod — `IDP_GITHUB_CLIENT_ID_PROD`/`IDP_GITHUB_CLIENT_SECRET_PROD` |
| `ghcr` (приватные образы) | `kubectl create secret docker-registry` с PAT | `GITHUB_TOKEN` с `read:packages` |

`deploy.sh` и `idp-github.sh` подхватывают `deploy/.env` автоматически; в CI файла нет — секреты `IDP_GITHUB_*` приходят из GitHub Environment и передаются скриптам как переменные окружения. Случайно сгенерированные пароли не перегенерируются: `secrets.sh` пропускает существующие Secret, а ZITADEL masterkey менять нельзя.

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
| пробы | `GET /health`, `GET /ready` (также `GET /readiness`) |
| запись на диск | только `/tmp` |
| env | `ConnectionStrings__Postgres`, `RabbitMq__Host/Username/Password`, `Auth__Authority/Audience/MetadataAddress/RequireHttpsMetadata`, `InternalApi__Key`, `InternalApi__AppUrl` (realtime) |
| очереди | `shubcord-worker`, `shubcord-realtime`, без окружения в имени: у каждого окружения свой RabbitMQ |
| пути | API `/api`, SignalR `/hub`, внутренний API не под `/api`: наружу не маршрутизируется |
| миграции | Job `migrate` запускает образ `app` с `--apply-migrations`, Job `migrate-worker` — миграции проекций worker |
| фронт | конфиг из `/config.js`, nginx пишет pid и temp только в `/tmp` (как nginx-unprivileged) |

На Zitadel контракт не распространяется: его ставит официальный чарт, вход — `admin@zitadel.<ExternalDomain>`, Routes `auth.*` создаёт релиз idp.

Внутренний сервис `idp-actions` (порт 80 → 8090) наружу не маршрутизируется: его вызывает только Zitadel как Actions V2 target. NetworkPolicy разрешает трафик `zitadel` → `idp-actions`.

## Локальный запуск

### Docker Compose

Заполните один `deploy/.env` по шаблону `deploy/.env.example`. Для входа через
GitHub нужны значения `GITHUB_IDP_CLIENT_ID_STAGE` и `GITHUB_IDP_CLIENT_SECRET_STAGE`.
Callback GitHub OAuth App — `http://auth.stage.shubcord.localhost:8000/idps/callback`.
Для `ZITADEL_MASTERKEY` используйте `openssl rand -hex 16`, для
`ZITADEL_DB_PASSWORD` — `openssl rand -hex 16`, для `ZITADEL_ADMIN_PASSWORD` —
случайный пароль с верхним и нижним регистром, цифрой и спецсимволом.
Для `INTERNAL_API_KEY` используйте `openssl rand -hex 32`. Compose передаёт
одинаковый ключ в `app` и `realtime`.

```bash
docker compose --env-file deploy/.env up --build -d --wait
```

Эту же команду запускает `make compose`. Откройте [Shubcord](http://localhost:8080).
Compose настраивает ZITADEL Login V2, получает публичные настройки SPA из ZITADEL
и отдаёт их через `/config.js`. Значения `VITE_APP_AUTH_*` из старого локального
файла для Compose не нужны. REST `/api`, выдача ticket `/hub/ticket` и WebSocket
`/hub` доступны на том же адресе, что и SPA.
App, Worker и Realtime экспортируют трассы в локальный VictoriaTraces.
Compose запускает `idp-actions` для заполнения профиля GitHub. Обработчик
доступен ZITADEL по внутренней сети Compose.

Если DNS VPN возвращает ZITADEL адреса из `198.18.0.0/15` для `github.com` и
`api.github.com`, можно создать локальный `docker-compose.override.yml` рядом
с `docker-compose.yml`. Укажите актуальные публичные IPv4-адреса этих доменов
из DNS-over-HTTPS в `services.zitadel.extra_hosts` и повторите команду запуска.
Compose подхватит файл автоматически. Обновите записи при смене адресов.

### Minikube

Нужны `helmfile` v1 и плагин `helm-diff` (для `helmfile diff`):

```bash
brew install helmfile
helm plugin install https://github.com/databus23/helm-diff --verify=false
```

```bash
cp deploy/.env.example deploy/.env   # GitHub OAuth App, см. «Секреты»
make up                # minikube с Calico, Traefik, логи, секреты, выкатка stage
make local             # то же плюс локальные образы app/web, миграции и port-forward
make open              # localhost:8000, держит терминал
make idp               # консоль ZITADEL: localhost:8000/ui/console
make logs              # UI логов localhost:9428/select/vmui
make traces            # UI трассировок localhost:10428/select/vmui
make traces-check      # тестовые трассы из stage, падает, если не дошли
make down              # остановить кластер: данные, секреты и кэш образов сохраняются
make destroy           # удалить кластер вместе с секретами и данными
curl -fsS http://stage.shubcord.localhost:8000/api/health
```

`make local` собирает и загружает в minikube образы App, Worker, Realtime и Web.
Helm сначала применяет миграции App. Затем Job Worker объявляет топологию
RabbitMQ и применяет миграции проекций. После этого Helm запускает сервисы,
включая одну реплику `realtime`.
Приложение открывается на `http://stage.shubcord.localhost:8000`.
При отсутствии настроенного GitHub IdP доступен вход с учётной записью
локального Zitadel.

При потере готовности RabbitMQ или App Kubernetes исключает Realtime из
эндпоинтов Service. Новые подключения ждут восстановления зависимости.
Открытые WebSocket остаются подключёнными и получают `ServiceStateChanged`.

Локальному экземпляру для готовности также нужны `RabbitMq:Host`,
`InternalApi:AppUrl` и `InternalApi:Key`. Compose задаёт эти параметры автоматически.

`make deploy` перевыкатывает после правок чартов, `make deploy ENV=prod` выкатывает prod. Посмотреть, что изменится в кластере, без выкатки: `helmfile -f deploy/helmfile.yaml.gotmpl -e stage -l tier=app diff`.

## Заглушки

Пока нет образов, вместо сервисов `traefik/whoami`, миграции пропускаются (`placeholders: true` в `charts/app/values.yaml`). Когда образы появятся, поставить `false`. Тег передаёт CD: `IMAGE_TAG=<sha> deploy.sh <env>`, без тега чарт не соберётся, `latest` не уйдёт.

Образы из ghcr приватные, нужен Secret `ghcr` (без него `deploy.sh` не стартует):

```bash
kubectl -n shubcord-stage create secret docker-registry ghcr \
  --docker-server=ghcr.io --docker-username=<github-user> --docker-password=<PAT с read:packages>
```


## Публичный stage на K3s

Домен покупать не нужно: используйте `sslip.io`. Хост вида
`stage.<статический-ip>.sslip.io` и `auth.stage.<статический-ip>.sslip.io`
резолвятся в этот IP без настройки DNS. Например, для IP `203.0.113.10`
это `stage.203.0.113.10.sslip.io`.

1. Подготовьте отдельную stage-ВМ со статическим IP. Установите K3s с `--disable=traefik`
   и оставьте включённым ServiceLB. Откройте TCP 443 для браузеров, TCP 22 для раннера
   GitHub Actions и TCP 80 для HTTP-01 проверки Let's Encrypt. Оставьте TCP 6443
   закрытым извне.
2. Настройте кластер от имени администратора:

   ```bash
   kubectl create namespace traefik
   STAGE_DOMAIN=stage.203.0.113.10.sslip.io deploy/scripts/cluster.sh
   deploy/scripts/secrets.sh stage
   ```

   `cluster.sh` ставит cert-manager, Traefik, Gateway, `ClusterIssuer` Let's Encrypt
   и `Certificate` для `$STAGE_DOMAIN` и `auth.$STAGE_DOMAIN`, затем ждёт готовности
   сертификата. Секрет `shubcord-stage-tls` создаётся автоматически и продлевается
   cert-manager. Если домен появится позже, укажите его в `STAGE_DOMAIN`, направьте
   A-записи на статический IP и повторите `cluster.sh`; callback GitHub OAuth App
   тоже нужно обновить. Схема выкладки не меняется.

   CD обновляет Secret `ghcr` перед выкаткой из `GITHUB_TOKEN`; для ручной
   выкатки создайте его по инструкции выше.
3. В настройках GitHub OAuth App укажите callback
   `https://auth.<STAGE_DOMAIN>/idps/callback`, например
   `https://auth.stage.203.0.113.10.sslip.io/idps/callback`.
4. На ВМ добавьте публичный ключ CI в `authorized_keys` пользователя `shubcord`.
   Разрешите ему SSH-перенаправление на `127.0.0.1:6443` и чтение
   `/etc/rancher/k3s/k3s.yaml` через `sudo -n cat`. Этот kubeconfig даёт права
   администратора выделенного stage-кластера. Строку `known_hosts` составьте
   из `STAGE_DOMAIN` и публичного SSH-ключа сервера, сверенного через консоль ВМ.
5. В GitHub Environment `stage` задайте переменные и секреты:

   | Где | Имена и значения |
   |---|---|
   | Variables | `VM_ID` — ID stage-ВМ, `STAGE_DOMAIN` — публичный хост, например `stage.203.0.113.10.sslip.io`, `SSH_KNOWN_HOSTS` — строка с проверенным ключом сервера |
   | Secrets | `YC_SA_KEY` — JSON-ключ сервисного аккаунта с ролью `compute.operator` на этой ВМ, `SSH_PRIVATE_KEY` — приватный ключ CI |
   | Secrets | `IDP_GITHUB_CLIENT_ID_STAGE` и `IDP_GITHUB_CLIENT_SECRET_STAGE` — ключи GitHub OAuth App |
6. В GitHub Environment `stage` разрешите деплой только из ветки `dev`.
   Для ручного запуска GitHub требует `.github/workflows/cd.yml` в ветке по умолчанию (`main`).
7. Дождитесь успешного CI для последнего коммита в `dev`. Откройте **Actions → CD → Run workflow**,
   выберите ветку `dev`. При первом запуске включите `bootstrap`: workflow выполнит
   `cluster.sh` и `secrets.sh`, затем выкатит приложение. Повторные выкладки
   запускайте без `bootstrap`. Workflow запустит ВМ, подключится к K3s через
   SSH-туннель и проверит HTTPS, `/api/health` и адрес издателя OIDC.
8. Для приёмки войдите через GitHub и проверьте обмен сообщениями между двумя сессиями.
   Workflow оставит ВМ включённой на час после проверок, затем остановит её.
   GitHub Actions держит одну выкладку в ожидании. Если в этот момент запустить ещё
   одну выкладку, она заменит ожидающую. При потере раннера проверьте статус ВМ
   в консоли Яндекс Облака.
