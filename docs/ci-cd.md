# CI/CD

GitHub Actions. Один репозиторий, четыре своих образа: `app`, `worker`, `realtime`, `web` (nginx + статика фронта). IdP берём готовым образом, не собираем.

## Примерный репозиторий

```
src/
  App/
  Worker/
  Realtime/
  Shared/      # контракты событий, общий код
frontend/      # React + Vite, образ web
deploy/
  helmfile.yaml.gotmpl  # все Helm-релизы
  charts/      # Helm-чарты infra и app
  values/      # stage.yaml, prod.yaml
  cluster/     # values Traefik, VictoriaLogs, Vector
  scripts/     # установка кластера, деплой
```

Монорепо: сервисы делят контракты из `Shared`, изменение контракта проходит одним PR.

## Общая схема

```mermaid
flowchart LR
  pr[PR] --> ci[CI]
  ci -->|merge| dev[dev]
  dev -->|"Run workflow после CI"| stage[(stage)]
  dev -->|merge| main[main]
  main -->|tag v*| prod[(prod)]
```

- Для блокировки слияния администратор должен сделать проверки CI обязательными.
- Выкладка на `stage` запускается вручную из `dev`. Выкладка в `prod` по тегу на `main` остаётся в плане.

## CI

[CI](../.github/workflows/ci.yml) запускается на каждый PR, в том числе в чужую
фичевую ветку, и на push в `dev` и `main`. В PR проверка запускается, только если PR меняет её папку:
`Backend <сервис>` для `backend/shubcord/<сервис>.*/` и корня `backend/shubcord/`,
`Frontend checks` для `frontend/`, `Workflow checks` для `.github/`, `Chart checks` для `deploy/`.
Файлы `.md` проверки не запускают. Изменение `ci.yml` запускает все. На push в `dev` и `main`
запускаются все проверки.
Образ сервиса собирается последним шагом его проверки, только если все предыдущие шаги прошли.
`required-ok` собирает итог: пропущенная проверка считается успешной.
Новый push в PR отменяет незаконченный прогон этого PR.

Новый .NET сервис добавляется в `ci.yml` двумя строками: фильтр с его папками в job `changes`
и запись `{name, dockerfile}` в список сервисов. Его проекты должны называться `<сервис>.*`.
Для `worker` тестовое решение дополнительно включает `app.Application`, `app.Domain`,
`app.Infrastructure` и `shubcord.Contracts`: интеграционные тесты используют миграции App
и общие контракты событий.

Actions закреплены по SHA коммита, рядом указана версия. Dependabot раз в
месяц открывает в `dev` один PR с обновлениями всех actions. Версии младше
7 дней он не предлагает.

| Проверка | Локальные команды |
|---|---|
| `Backend <сервис>` | В `backend/shubcord` под SDK .NET 8 собрать решение из проектов сервиса: `dotnet new sln -n app -o /tmp/ci` и `dotnet sln /tmp/ci/app.sln add app.*/*.csproj`. Для него выполнить `dotnet restore`, `dotnet build --no-restore`, `dotnet test --no-build --no-restore` и `dotnet format --verify-no-changes --no-restore`. Ошибки форматирования исправляет `dotnet format`. Покрытие тестами CI выводит в Summary прогона, порога нет. Уязвимые пакеты показывает `dotnet list package --vulnerable --include-transitive`: CI выводит предупреждение, проверка не падает. Затем из корня репозитория `docker build -f backend/shubcord/Dockerfile .`. |
| `Frontend checks` | В `frontend/shubcord` под Node.js 22 и pnpm из `packageManager` в `package.json` выполнить `pnpm install --frozen-lockfile`, `pnpm lint`, `pnpm exec vitest run` и `pnpm build`, который включает проверку типов. Затем из корня репозитория `docker build -f frontend/shubcord/Dockerfile .`. Уязвимости в зависимостях показывает `pnpm audit --prod`: CI выводит предупреждение, проверка не падает. |
| `Chart checks` | Из корня репозитория выполнить `helm lint deploy/charts/<app или infra> -f deploy/values/<env>.yaml --strict` для обоих чартов и окружений. Затем отрендерить релизы `helmfile -f deploy/helmfile.yaml.gotmpl -e <env> template --skip-tests` и проверить результат `kubeconform -strict` по схемам Kubernetes 1.37 (версия `stable` в minikube) и каталогу CRD datreeio. |
| `Workflow checks` | Из корня репозитория выполнить `actionlint` (ошибки синтаксиса и выражений) и `zizmor .github` (небезопасные настройки workflow). |

После первого успешного запуска администратор может сделать `required-ok`
обязательной для слияния в обе ветки. Отдельные проверки обязательными не
делаем: при новом job или новом сервисе в matrix не нужно менять настройки
репозитория, `required-ok` учтёт их через `needs`.

Образы в CI не публикуются, слои кешируются в кеше GitHub Actions отдельно для каждого образа.

### План расширения CI

Сейчас сервисы не ссылаются друг на друга, и затронутый сервис выбирается по папкам.
Когда появится общий `Shared`, фильтр по папкам заменим выбором затронутых
.NET проектов через `dotnet-affected`. Интеграционные тесты worker на Testcontainers
(Postgres и RabbitMQ в Docker) уже входят в job `Backend worker`. Если таких тестов
станет много, вынесем их в отдельный job: он медленный и падает по другим причинам,
unit даёт быстрый ответ.

#### Как будет определяться затронутое

1. `git diff` с базовой веткой PR даёт изменённые файлы.
2. Файл относится к проекту, в папке которого лежит.
3. Добавляются все проекты, которые зависят от изменённых через `ProjectReference`, в том числе тестовые.
4. Если затронут `App`, затронут и `web`: типы фронта генерируются из OpenAPI.

Шаг 3 делает `dotnet-affected` по `.csproj`, руками граф не поддерживаем. Шаг 4 отдельное правило: фронт не .NET проект, `dotnet-affected` его не видит.

| Изменилось | Затронуто |
|---|---|
| `src/App/` | `App`, `App.Tests`, `web` |
| `src/Shared/` | все сервисы, их тесты и `web` |
| `frontend/` | `web` |
| `Directory.*.props` | все .NET проекты |
| `global.json`, `.github/workflows/` | всё, отдельной проверкой: `dotnet-affected` про них не знает |

Сервисы общаются через RabbitMQ, а не через `ProjectReference`. Связь видна только через контракты событий, поэтому **контракты событий лежат только в `Shared`**.

## CD

Откройте **Actions → CD → Run workflow** и выберите `dev`. CD проверит последний запуск
`ci.yml` по push в `dev` для выбранного SHA. Публикация начнётся после успешного CI.
Для появления кнопки файл `cd.yml` должен быть в ветке по умолчанию (`main`).
[Подготовка stage](deploy.md#публичный-stage-на-k3s).

```mermaid
flowchart LR
  run["Run workflow · dev"] --> verify["Успешный CI для SHA"]
  verify --> push[docker build + push]
  push --> vm["Запуск ВМ и SSH-туннель"]
  vm --> deploy["Helmfile: infra → idp → app"]
  deploy --> check["HTTPS, /api/health и OIDC"]
  check --> stop["Остановка ВМ через 15 минут"]
```

- Первый запуск CD выполняется с `bootstrap`: `cluster.sh` ставит cluster-tier и сертификат, `secrets.sh` создаёт начальные Secret. Повторные выкладки идут без `bootstrap`.
- Образы stage получают тег `<sha>-<run_id>` в `ghcr.io/<владелец>/<репозиторий>-<сервис>`. Helmfile развёртывает их по digest.
- Собираются все четыре образа с одним `<sha>`: в кластере всегда согласованный набор версий. Слои кешируются в кеше GitHub Actions, поэтому это дёшево.
- Job `migrate` запускает EF Core миграции App для схемы `public`. Затем Job `migrate-worker` из образа Worker объявляет очередь и привязки RabbitMQ и создаёт/мигрирует схему `read_model`. Свою схему IdP ведёт сам.
- Оба задания являются hook релиза `app`. Helm обновляет сервисы после успешного завершения обоих заданий.
- Миграции обратно совместимые: пока идёт выкатка, старый код работает с новой схемой. Колонку сначала добавляем, удаляем следующим релизом.
- Релизы ставит `deploy.sh` через helmfile (ADR-008), на раннере нужен `helmfile` v1.
- `wait` у релизов ждёт, пока поды пройдут readiness. Не прошли, значит job падает.
- Откат релиза приложения выполняется через `helm rollback app`. Перед откатом проверьте совместимость с уже выполненными миграциями.

## Чистка образов

Workflow по расписанию на `snok/container-retention-policy`, по всем четырём образам.

| Образы | Храним |
|---|---|
| prod (`v*`) | последние 5 |
| stage (тег `<sha>-<run_id>`, без `v*`) | последние 10 |
| без тегов | удаляем |

Лимиты раздельные: частые деплои на stage не вытесняют образ, который крутится в prod. Образ с тегом `v*` считается prod.

Кеш образов на нодах кластера чистит kubelet сам.

## Окружения

```mermaid
flowchart LR
  gh[GitHub Actions] -->|Запуск и остановка| yc[Яндекс Облако]
  gh -->|SSH-туннель| stage[K3s на stage-ВМ]
  registry[GHCR] -->|Образы| stage
```

Публичный `stage` работает на выделенной ВМ. Настройки окружений лежат в
`deploy/values/<env>.yaml`. Для `stage` GitHub Actions передаёт публичный хост
через `STAGE_DOMAIN`. Домен покупать не обязательно: подойдёт
`stage.<статический-ip>.sslip.io`, а TLS выпустит Let's Encrypt через cert-manager.

`realtime` всегда `replicas: 1` в обоих окружениях: ticket хранится в памяти пода (ADR-006). При выкатке новый под поднимается до остановки старого, и ticket старого не найдётся. Поэтому для `realtime` стратегия `Recreate`, а клиент при ошибке подключения запрашивает ticket заново.

Gateway API и Traefik ставятся один раз на кластер (ADR-004), не в CD: CRD Gateway API поставляет чарт Traefik. Для публичного stage там же ставятся cert-manager и `Certificate` Let's Encrypt с HTTP-01 через Gateway: порт 80 открыт наружу, сертификат продлевается автоматически. Скрипт `deploy/scripts/cluster.sh`: CRD и релизы helmfile с меткой `tier: cluster`, среди них сбор логов ([logging.md](logging.md)). Администратор запускает скрипт при подготовке кластера. Без Gateway API и Traefik CD упадёт на `HTTPRoute`.

В каждом namespace свой IdP со своей БД. Настройки IdP (клиенты, redirect URI) должны храниться в репозитории, а не в админке. Для ZITADEL (ADR-007) применяем их через Terraform-провайдер или Management API из CI.

Конфиг `web` (адрес IdP, client id, project id, id GitHub-провайдера) не вшивается при сборке: образ один на stage и prod. Nginx отдаёт его файлом `config.js` из ConfigMap, значения собираются из домена окружения и живого IdP.

## Секреты

| Где | Что |
|---|---|
| GitHub Secrets | `YC_SA_KEY`, `SSH_PRIVATE_KEY`, OAuth-секреты GitHub |
| K8s Secrets | пароли БД, БД IdP и RabbitMQ, `InternalApi__Key`, masterkey ZITADEL, учётка админа IdP, `imagePullSecret` для ghcr |

Общего ключа JWT нет: сервисы проверяют токен по публичным ключам IdP (JWKS). `Auth__Authority`, `Auth__Audience`, `Auth__MetadataAddress`, `Auth__RequireHttpsMetadata` в env сервисов из ConfigMap `auth`, не секреты.

У фронта нет client secret: вход через Authorization Code + PKCE, это публичный клиент.

Для push в ghcr используется встроенный `GITHUB_TOKEN`. В git секретов нет.

## Открытые вопросы

- Как применять настройки ZITADEL из репозитория: Terraform-провайдер vs Management API (ADR-007).
