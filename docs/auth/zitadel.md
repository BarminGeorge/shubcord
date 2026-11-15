# ZITADEL

ZITADEL — self-hosted IdP (identity provider): хранит пользователей и выдаёт JWT. У нас он стоит отдельным Helm-релизом `idp`; входит в систему через него SPA, а `app`/`realtime` проверяют токены по его публичным ключам. Свой экран входа рисует SPA, hosted login ZITADEL при обычном входе не показывается. Протокольные термины (OIDC, PKCE, JWKS, claims) — в [auth/api.md](api.md), здесь — про сам ZITADEL и работу с ним.

## Как это выглядит для пользователя

```mermaid
flowchart LR
  u[Пользователь] --> spa["SPA<br/>свой экран входа"]
  spa -->|"authorize + scope idp"| z["ZITADEL"]
  z -->|"сразу redirect"| gh[GitHub]
  gh -->|"профиль"| z
  z -->|"code, затем токены"| spa
  spa -->|"Bearer JWT"| api["app / realtime"]
  api -.->|"JWKS (редко)"| z
```

Пользователь нажимает «Войти через GitHub» на экране SPA. SPA добавляет в authorization request reserved scope `urn:zitadel:iam:org:idp:id:{githubIdpId}`, поэтому ZITADEL не показывает свой выбор провайдера, а сразу перенаправляет в GitHub. После GitHub пользователь возвращается в SPA уже с токенами. Паролей в нашей системе нет: единственная локальная учётка — служебный админ.

Если `githubIdpId` не передан в `/config.js` (GitHub не настроен), scope не добавляется: вход остаётся рабочим, но ZITADEL покажет свой hosted login.

## Термины

| Термин | Простыми словами |
|---|---|
| Instance | Один экземпляр ZITADEL со своей БД. У нас один на окружение. |
| Organization (org) | Группа внутри инстанса: пользователи, проекты, политики. У нас одна — `ZITADEL`. |
| Project | Контейнер для приложений и ролей. У нас `shubcord`, его id — это `Auth__Audience` и `aud` в JWT. |
| Application (клиент) | Приложение, которому разрешён вход. У нас OIDC-клиент `shubcord-web` для SPA; его `clientId` лежит в `/config.js`. |
| Provider (внешний IdP) | Источник входа: GitHub. Хранится в инстансе и привязывается к login policy; его id SPA получает как `githubIdpId` из `/config.js`. |
| Login policy | Правила входа: разрешён ли внешний IdP, локальные пароли, регистрация. |
| Service account | Нечеловеческая учётка для API (у нас `iam-admin`, создаёт чарт). |
| PAT | Personal Access Token — токен service account для Management/Admin API. |
| Console | Веб-админка ZITADEL (`/ui/console`). |
| Masterkey | Ключ шифрования данных в БД ZITADEL. Менять нельзя: потеря = потеря пользователей и сессий. |
| ExternalDomain / ExternalPort | Публичный адрес и порт issuer'а. У нас `auth.<домен>:8000`; `redirect_uri` — адрес SPA `<домен>:8000`. |

## Что создаётся и как

```mermaid
flowchart LR
  infra["релиз infra<br/>БД idp-postgres"] --> idp["релиз idp<br/>ZITADEL + login UI<br/>init/setup jobs"]
  idp --> setup["idp-setup.sh<br/>проект shubcord<br/>клиент shubcord-web"]
  setup --> gh["idp-github.sh<br/>GitHub provider<br/>login policy"]
  gh --> app["релиз app<br/>Auth__Audience, clientId,<br/>githubIdpId → /config.js"]
  app --> act["idp-actions.sh<br/>Actions V2 target<br/>имя/фамилия/почта из GitHub"]
```

Всё делает `deploy.sh` (см. [deploy.md](../deploy.md)): ставит БД и ZITADEL, заводит проект, клиента и redirect URI, подключает GitHub, затем передаёт id проекта и провайдера в приложение. Скрипты идемпотентны — повторный `make deploy` обновляет, а не дублирует.

GitHub — OAuth-провайдер и не возвращает отдельные `given_name`/`family_name` (а при приватной почте — и `email`), поэтому Zitadel на первом входе просит дозаполнить профиль («Complete your data»). Сервис `idp-actions` и Actions V2 target `shubcord-github-profile` подставляют имя, фамилию (из `name`, иначе `login`), никнейм и подтверждённую почту (из `email`, fallback — `<login>@users.noreply.github.com`) в ответ `RetrieveIdentityProviderIntent`; target и execution настраивает `idp-actions.sh`. Если сервис недоступен, вход не ломается: Zitadel покажет обычную форму.

Чтобы ZITADEL не показывал свой экран выбора провайдера, SPA передаёт scope `urn:zitadel:iam:org:idp:id:{githubIdpId}`. Id провайдера уникален для инстанса, поэтому `idp-github.sh` печатает его, `deploy.sh` передаёт в Helm, а чарт кладёт в `/config.js`. Ничего в git не хардкодится.

**Источник правды — скрипты, не консоль.** `idp-setup.sh` при каждом деплое перезаписывает настройки проекта/клиента, `idp-github.sh` — провайдера и login policy. Правки, сделанные только в консоли, следующий деплой отменит; меняйте скрипт.

## Вход в консоль

```bash
make idp     # проброс :8000 и адрес консоли
```

Открыть `http://auth.stage.shubcord.localhost:8000/ui/console`, логин `admin@zitadel.<ExternalDomain>` (для stage — `admin@zitadel.auth.stage.shubcord.localhost`). Пароль:

```bash
kubectl -n shubcord-stage get secret zitadel -o jsonpath='{.data.admin-password}' | base64 -d
```

Там же `masterkey` — сохраните оба значения в менеджер паролей. Пароль можно сменить в консоли, masterkey — никогда.

## Повседневные задачи

| Задача | Что делать |
|---|---|
| Изменить redirect URI или настройки SPA-клиента | Править `idp-setup.sh` (список `redirectUris`), затем `make deploy`. Dev-адреса `http://localhost:5173/...`, `http://localhost:8080/...` и `http://localhost:4173/...` (preview) уже включены. |
| Изменить экран входа SPA | `frontend/shubcord/src/modules/auth/ui/AuthScreen.tsx`; токены Glaze — `src/app/css/tokens.css`. |
| Вернуть hosted login ZITADEL | Убрать `githubIdpId` из `/config.js` или scope `urn:zitadel:iam:org:idp:id:{id}` из `buildAuthScopes` в `src/modules/auth/lib/oidc.ts`. |
| Убрать экран «Complete your data» при входе через GitHub | Сервис `idp-actions` + Actions V2 target/execution; настройка — `idp-actions.sh`, код — `deploy/charts/app/templates/actions-configmap.yaml`. |
| Добавить ещё клиент/сервис | Добавить в `idp-setup.sh` или создать в консоли, если клиент не перезаписывается скриптом. |
| Подключить другой вход (Google и т.п.) | По образцу `idp-github.sh`: `POST /admin/v1/idps/<провайдер>` + login policy. |
| Посмотреть пользователей, сессии, ключи | Консоль: Organization → Users / Projects / Settings. |
| Роли и claims | Project roles в консоли; SPA запрашивает их scope'ом. Отдельный ADR. |
| Обновить ZITADEL | Поднять `version` релиза `idp` в `deploy/helmfile.yaml.gotmpl`, сначала бэкап. |
| Бэкап | `kubectl -n shubcord-stage exec idp-postgres-0 -- sh -c 'PGPASSWORD=$POSTGRES_PASSWORD pg_dump -U idp idp' > idp.sql` плюс Secret `zitadel` (masterkey). |
| Логи | `make logs` (Vector/VictoriaLogs) или `kubectl -n shubcord-stage logs deploy/idp-zitadel`. |

## Секреты

| Объект | Что внутри | Кто использует |
|---|---|---|
| Secret `zitadel` | `masterkey`, `admin-password` | ZITADEL, вход админа |
| Secret `idp-postgres` | пароль БД ZITADEL | `idp-postgres`, ZITADEL |
| Secret `iam-admin` | ключ service account | Admin/Management API |
| Secret `iam-admin-pat` | PAT (`pat`) | `idp-setup.sh`, `idp-github.sh` |
| `deploy/.env` (не в git) | GitHub OAuth App id/secret, своя пара на окружение (`..._STAGE`, `..._PROD`) | `idp-github.sh` |

Правила: masterkey не менять и хранить вне кластера; секреты не коммитить и не логировать; в CI те же переменные приходят из GitHub Environment secrets; PAT можно перевыпустить, masterkey — нет.