# Shubcord

Чат с серверами, каналами и приглашениями. Пользователь создаёт сервер, отправляет
другу код приглашения и видит его сообщения без обновления страницы.
После сетевого сбоя клиент может повторить отправку с тем же ключом без дубля.

[Быстрый старт](#быстрый-старт) · [Minikube](#minikube) · [Яндекс Облако](#яндекс-облако) · [Проверки](#проверки) · [Документация](#документация)

| Где запустить | Команда после настройки | Где открыть |
|---|---|---|
| Docker Compose | `make compose` | [localhost:8080](http://localhost:8080) |
| Minikube | `make local` | [stage.shubcord.localhost:8000](http://stage.shubcord.localhost:8000) |
| Облачный stage | GitHub Actions → CD → Run workflow → `dev` | `https://<STAGE_DOMAIN>` |

## Быстрый старт

Понадобятся Git, Docker с Compose v2, Bash и OpenSSL. Команды приведены для
macOS и Linux. Для Windows подойдёт WSL2 с интеграцией Docker Desktop.
Сборка приложения идёт внутри Docker. Освободите порты 8080, 8000, 5007,
9464–9466 и 10428. Compose и Minikube используют один порт 8000.

### 1. Получить код

```bash
git clone --branch dev https://github.com/BarminGeorge/shubcord.git
cd shubcord
docker info
docker compose version
```

Если проверяете отдельную ветку, переключитесь на неё перед сборкой.

### 2. Создать локальные секреты

В корне свежей копии выполните один раз. Команды сохранят значения в
игнорируемом Git файле и не перезапишут существующую конфигурацию.

```bash
if [ ! -e deploy/.env ]; then
  (
    umask 077
    {
      printf 'ZITADEL_MASTERKEY=%s\n' "$(openssl rand -hex 16)"
      printf 'ZITADEL_DB_PASSWORD=%s\n' "$(openssl rand -hex 16)"
      printf 'ZITADEL_ADMIN_PASSWORD=Aa1!%s\n' "$(openssl rand -hex 16)"
      printf 'INTERNAL_API_KEY=%s\n' "$(openssl rand -hex 32)"
    } > deploy/.env
  )
fi
docker compose --env-file deploy/.env config --quiet
```

Если файл уже есть, сверьте его с [шаблоном](deploy/.env.example). Сохраните
мастер-ключ ZITADEL и пароль базы на всё время жизни томов Docker.

Для локальной учётной записи достаточно ZITADEL — сервиса входа.
Для кнопки **«Продолжить с GitHub»** дополнительно создайте GitHub OAuth App
с адресом возврата `http://auth.stage.shubcord.localhost:8000/idps/callback`.
Допишите в `deploy/.env` значения `GITHUB_IDP_CLIENT_ID_STAGE` и
`GITHUB_IDP_CLIENT_SECRET_STAGE` до запуска.

### 3. Запустить чат

```bash
make compose
# Без make выполните эквивалентную команду
# docker compose --env-file deploy/.env up --build -d --wait

docker compose --env-file deploy/.env ps -a
curl -fsS http://localhost:8080/api/health
curl -fsS http://localhost:5007/readiness
```

Оба запроса должны вернуть HTTP 200. Задачи `migrate`, `migrate-worker`
и `idp-bootstrap` завершаются с кодом 0. Откройте [чат](http://localhost:8080),
нажмите **«Войти через Zitadel»** и войдите в локальную учётную запись.
При первом входе создайте её на странице ZITADEL. Публичные настройки
клиент получает из [config.js](http://localhost:8080/config.js).

**Проверка вдвоём.** В первом браузере создайте сервер и канал, скопируйте код
приглашения. Во втором профиле войдите другим пользователем и присоединитесь
по коду. Отправьте сообщение, измените его и удалите. В первом окне проверьте
обновления без перезагрузки.

| Задача | Команда |
|---|---|
| Посмотреть логи | `make compose-logs` |
| Проверить миграции | `docker compose --env-file deploy/.env logs migrate migrate-worker` |
| Остановить с сохранением данных | `make compose-down` |
| Запустить после правок | `make compose` |

## Minikube

Minikube запускает Kubernetes на компьютере. Подготовьте Docker, Make,
Minikube, kubectl, Helm, Helmfile v1, OpenSSL, curl и Python 3.
Выделите Docker минимум 4 ядра и 6 ГБ памяти для узла, оставьте ресурсы для сборки.
Остановите локальный Compose и убедитесь, что используете локальный профиль Minikube.

```bash
make local
kubectl -n shubcord-stage get pods,jobs
curl -fsS http://stage.shubcord.localhost:8000/api/health
```

Команда создаёт кластер с Calico, собирает четыре образа, загружает их
в Minikube, применяет Helm-релизы и открывает порт 8000 через Traefik.
Секреты PostgreSQL, RabbitMQ, внутреннего API и ZITADEL создаёт
[secrets.sh](deploy/scripts/secrets.sh). Параметры GitHub OAuth берутся из
`deploy/.env`. Для повторного открытия порта используйте `make open`,
для остановки с сохранением данных — `make down`.

## Яндекс Облако

Облачный стенд **stage** работает на виртуальной машине с K3s — компактной
сборкой Kubernetes. Машина и статический IP готовятся заранее.
[Пайплайн CD](.github/workflows/cd.yml) запускается вручную из ветки `dev`.

### Подготовить один раз

1. Установите K3s с `--disable=traefik`, оставьте ServiceLB включённым.
   Разрешите HTTPS на 443, проверку сертификатов на 80 и SSH для раннера на 22.
   API Kubernetes на 6443 доступен через SSH-туннель.
2. Направьте `STAGE_DOMAIN` и `auth.<STAGE_DOMAIN>` на статический IP.
   Можно использовать `stage.<IP>.sslip.io`. Задайте callback облачного
   GitHub OAuth App как `https://auth.<STAGE_DOMAIN>/idps/callback`.
3. Подготовьте пользователя `shubcord` для SSH и доступ к конфигурации K3s
   по [инструкции деплоя](docs/deploy.md). Сверьте ключ хоста через консоль ВМ.
4. Ограничьте GitHub Environment `stage` веткой `dev` и заполните настройки.

| Где хранить | Имена | Назначение |
|---|---|---|
| Variables | `VM_ID`, `STAGE_DOMAIN`, `SSH_KNOWN_HOSTS` | ВМ, домен без схемы, проверенный ключ хоста |
| Secrets | `YC_SA_KEY`, `SSH_PRIVATE_KEY` | JSON-ключ сервисного аккаунта с ролью `compute.operator` на ВМ и ключ SSH |
| Secrets | `IDP_GITHUB_CLIENT_ID_STAGE`, `IDP_GITHUB_CLIENT_SECRET_STAGE` | Вход через GitHub |

### Выложить и проверить

В **Actions → CD → Run workflow** выберите `dev`. При первом запуске включите
`bootstrap`. Дальше запускайте с выключенным флагом.

1. CD проверяет успешный CI для выбранного коммита, собирает `app`, `worker`,
   `realtime` и `web`, публикует образы в GitHub Container Registry с тегом
   из SHA коммита и номера запуска.
2. [Скрипт управления ВМ](deploy/scripts/stage-vm.py) запускает машину.
   [Скрипт выкладки](deploy/scripts/stage-deploy.sh) открывает SSH-туннель
   и ждёт готовности узла. При `bootstrap` устанавливаются компоненты кластера,
   включая Traefik и cert-manager, выпускается TLS-сертификат и создаются секреты.
3. Helmfile разворачивает инфраструктуру и ZITADEL. Задачи миграции готовят
   БД и очереди до запуска новой версии сервисов в `shubcord-stage`.
4. CD проверяет сайт, `/api/health` и поле `issuer` в
   `https://auth.<STAGE_DOMAIN>/.well-known/openid-configuration`.
   Откройте `https://<STAGE_DOMAIN>` и пройдите проверку с двумя профилями.

**Окно проверки — один час** после проверок CD. Затем workflow останавливает
ВМ. При отмене запуска проверьте состояние машины в консоли Яндекс Облака.

## Как проходит сообщение

| Компонент | Что делает |
|---|---|
| **web** · React и TypeScript | Загружает историю по REST и получает изменения через SignalR |
| **app** · ASP.NET Core | Проверяет JWT и права, сохраняет сообщение и событие в одной транзакции PostgreSQL |
| **MassTransit** | Доставляет сохранённые события из таблицы outbox в RabbitMQ |
| **worker** | Обновляет историю, журнал и счётчики. Раз в 15 минут сверяет счётчики с состояниями сообщений |
| **realtime** | Проверяет доступ через внутренний API и уведомляет подключённых участников через `/hub` |

Для отправки нужен `Idempotency-Key` в формате UUID v4. В течение 24 часов
повтор того же запроса от одного пользователя возвращает исходный ответ.
Изменение тела при том же ключе даёт 409. Без ключа или с пустым текстом
API возвращает 400. [Контракт REST](docs/app/api.md)

### RabbitMQ

Каждое событие публикуется в отдельный обменник типа fanout с префиксом
`shubcord.events.`. RabbitMQ доставляет копию в каждую привязанную очередь.

| Суффиксы обменников | `shubcord-worker` | `shubcord-realtime` |
|---|:---:|:---:|
| `server-created`, `invite-created` | ✓ | — |
| `channel-created`, `member-joined`, `member-left` | ✓ | ✓ |
| `message-created`, `message-edited`, `message-deleted` | ✓ | ✓ |

После исчерпания повторов MassTransit переносит проблемное сообщение
в очередь с суффиксом `_error`. Перед повторной доставкой проверьте
версию события и причину ошибки в логах. [Контракты событий](docs/messaging/api.md)

## Проверки

Для разработки нужны .NET SDK 8, Docker для интеграционных тестов, Node.js 22
и pnpm версии из [package.json](frontend/shubcord/package.json).

```bash
cd backend/shubcord
dotnet restore shubcord.sln
dotnet build shubcord.sln --no-restore
dotnet format shubcord.sln --verify-no-changes --no-restore
dotnet test shubcord.sln --no-build

cd ../../frontend/shubcord
pnpm install --frozen-lockfile
pnpm lint
pnpm exec vitest run
pnpm build
```

При сборке локально и в CI анализаторы .NET проверяют работу с `ValueTask`,
повторный выброс исключений и шаблоны логов. Правила заданы в
[.editorconfig](backend/shubcord/.editorconfig) и [Directory.Build.props](backend/shubcord/Directory.Build.props).

### Диагностика

| Что видно | Что проверить |
|---|---|
| Порт занят или Docker сообщает `Pool overlaps` | Проверьте `docker ps` и `docker network ls`. Для `idp-actions` нужна свободная подсеть `10.255.255.248/29` |
| Не открывается вход | Проверьте `auth.stage.shubcord.localhost:8000`, `/config.js` и логи `idp-bootstrap` |
| Сервис запущен, но не принимает трафик | На порту сервиса `/health` проверяет состояние, `/ready` и `/readiness` показывают готовность |
| Счётчики расходятся | Проверьте [read_model.jobs](docs/db.md). Переменная Worker `Features__ReconcileCounters` управляет сверкой |
| Тесты обращаются к другому API | Проверьте локальный `VITE_APP_API_URL` в окружении и `frontend/shubcord/.env` |

В Compose метрики доступны на `localhost:9464/metrics`, `:9465/metrics`
и `:9466/metrics` для app, worker и realtime. Для просмотра трасс откройте
[VictoriaTraces](http://localhost:10428/select/vmui). В Minikube используйте
`make grafana`, `make logs`, `make metrics` и `make traces` в отдельных терминалах.

## Документация

[Архитектура](docs/architecture.md) · [База данных](docs/db.md) · [Аутентификация](docs/auth/zitadel.md) · [Решения команды](docs/adr/README.md) · [Деплой](docs/deploy.md) · [Мониторинг](docs/monitoring.md)
