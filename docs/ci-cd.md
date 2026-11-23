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
  dev -->|tag stage-*| stage[(stage)]
  dev -->|merge| main[main]
  main -->|tag v*| prod[(prod)]
```

- Для блокировки слияния администратор должен сделать проверки CI обязательными.
- Тег на `dev` выкатывает на stage, тег на `main` выкатывает в prod.

## CI

[CI](../.github/workflows/ci.yml) запускается на каждый PR в `dev` и `main` и на
push в эти ветки. В PR проверка запускается, только если PR меняет её папку:
`Backend checks` и `Docker app` для `backend/`, `Frontend checks` и `Docker web`
для `frontend/`, `Workflow checks` для `.github/`, `Chart checks` для `deploy/`. Изменение `ci.yml` запускает
все. На push в `dev` и `main` запускаются все проверки.
`required-ok` собирает итог: пропущенная проверка считается успешной.
Новый push в PR отменяет незаконченный прогон этого PR.

Actions закреплены по SHA коммита, рядом указана версия. Dependabot раз в
месяц открывает в `dev` один PR с обновлениями всех actions. Версии младше
7 дней он не предлагает.

| Проверка | Локальные команды |
|---|---|
| `Backend checks` | В `backend/shubcord` под SDK .NET 8 выполнить `dotnet restore shubcord.sln`, `dotnet build shubcord.sln --no-restore`, `dotnet test shubcord.sln --no-build --no-restore` и `dotnet format shubcord.sln --verify-no-changes --no-restore`. Ошибки форматирования исправляет `dotnet format shubcord.sln`. Покрытие тестами CI выводит в Summary прогона, порога нет. Уязвимые пакеты показывает `dotnet list shubcord.sln package --vulnerable --include-transitive`: CI выводит предупреждение, проверка не падает. |
| `Frontend checks` | В `frontend/shubcord` под Node.js 22 и pnpm из `packageManager` в `package.json` выполнить `pnpm install --frozen-lockfile`, `pnpm lint`, `pnpm exec vitest run` и `pnpm build`, который включает проверку типов. Уязвимости в зависимостях показывает `pnpm audit --prod`: CI выводит предупреждение, проверка не падает. |
| `Docker app`, `Docker web` | Из корня репозитория выполнить `docker build -f backend/shubcord/Dockerfile .` или `docker build -f frontend/shubcord/Dockerfile .`. Образ не публикуется. Слои кешируются в кеше GitHub Actions. |
| `Chart checks` | Из корня репозитория выполнить `helm lint deploy/charts/<app или infra> -f deploy/values/<env>.yaml --strict` для обоих чартов и окружений. Затем отрендерить релизы `helmfile -f deploy/helmfile.yaml.gotmpl -e <env> template --skip-tests` и проверить результат `kubeconform -strict` по схемам Kubernetes 1.37 (версия `stable` в minikube) и каталогу CRD datreeio. |
| `Workflow checks` | Из корня репозитория выполнить `actionlint` (ошибки синтаксиса и выражений) и `zizmor .github` (небезопасные настройки workflow). |

После первого успешного запуска администратор может сделать `required-ok`
обязательной для слияния в обе ветки. `Backend checks` и `Frontend checks`
обязательными не делаем: пропущенная проверка оставит PR без статуса, и его
нельзя будет слить.

### План расширения CI

В дальнейшем CI будет выбирать затронутые проекты, запускать интеграционные
тесты и собирать образы.

```mermaid
flowchart LR
  diff[git diff] --> affected[affected]
  affected -->|.NET проекты| build[build + lint]
  build --> unit[unit]
  build --> integration[integration]
  unit --> docker[docker-build]
  integration --> docker
  affected -->|web| web[lint + unit + typecheck + build]
  web --> docker
```

| Job | Что делает |
|---|---|
| `affected` | список затронутых проектов |
| `build + lint` | `dotnet build`, `dotnet format --verify-no-changes`, анализаторы |
| `unit` | unit-тесты |
| `integration` | интеграционные тесты на Testcontainers: Postgres и RabbitMQ в Docker |
| `web` | lint, Vitest, typecheck, build |
| `docker-build` | сборка образа без push |

Каждый job запускается matrix по списку из `affected`, проекты идут параллельно. Тестовые job берут из списка только тестовые проекты, `docker-build` только сервисы и `web`.

`integration` отдельно от `unit`: он медленный и падает по другим причинам, unit даёт быстрый ответ.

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

На тег `stage-*` или `v*`.

```mermaid
flowchart LR
  tag[tag] --> push[docker build + push]
  push --> infra[helmfile sync: infra]
  infra --> app[helmfile sync: app<br/>hook: Job миграций]
  app --> check[--wait: поды Ready]
```

- Образы: `ghcr.io/barmingeorge/shubcord-<сервис>`, теги `<sha>` и git-тег (`stage-12`, `v1.3.0`).
- Собираются все четыре образа с одним `<sha>`: в кластере всегда согласованный набор версий. Слои кешируются в кеше GitHub Actions, поэтому это дёшево.
- Job миграций запускается из образа `app` и применяет EF Core миграции основной БД. Схему своей БД IdP ведёт сам.
- Job миграций это hook релиза `app`: Helm ждёт его завершения. Миграция упала, значит релиз `failed`, сервисы не обновляются.
- Миграции обратно совместимые: пока идёт выкатка, старый код работает с новой схемой. Колонку сначала добавляем, удаляем следующим релизом.
- Релизы ставит `deploy.sh` через helmfile (ADR-008), на раннере нужен `helmfile` v1.
- `wait` у релизов ждёт, пока поды пройдут readiness. Не прошли, значит job падает.
- Откат: `helm rollback app` или перезапустить CD предыдущего тега.

## Чистка образов

Workflow по расписанию на `snok/container-retention-policy`, по всем четырём образам.

| Образы | Храним |
|---|---|
| prod (`v*`) | последние 5 |
| stage (`stage-*`, без `v*`) | последние 10 |
| без тегов | удаляем |

Лимиты раздельные: частые деплои на stage не вытесняют образ, который крутится в prod. Образ с тегами `stage-*` и `v*` одновременно считается prod.

Кеш образов на нодах кластера чистит kubelet сам.

## Окружения

```mermaid
flowchart LR
  gh[GitHub Actions] -->|kubeconfig| k8s
  subgraph k8s[кластер]
    s[ns shubcord-stage]
    p[ns shubcord-prod]
  end
  ghcr[(ghcr.io)] --> k8s
```

Один кластер, окружения разделены namespace. Отличия задаются в `deploy/values/<env>.yaml`: реплики, диски, домен.

`realtime` всегда `replicas: 1` в обоих окружениях: ticket хранится в памяти пода (ADR-006). При выкатке новый под поднимается до остановки старого, и ticket старого не найдётся. Поэтому для `realtime` стратегия `Recreate`, а клиент при ошибке подключения запрашивает ticket заново.

CRD Gateway API и Traefik ставятся один раз на кластер (ADR-004), не в CD: CRD из релиза `kubernetes-sigs/gateway-api`, Traefik Helm-чартом. Скрипт `deploy/scripts/cluster.sh`: CRD и релизы helmfile с меткой `tier: cluster`, среди них сбор логов ([logging.md](logging.md)). Для этого отдельный workflow с ручным запуском. Без них CD упадёт на `HTTPRoute`.

В каждом namespace свой IdP со своей БД. Настройки IdP (клиенты, redirect URI) должны храниться в репозитории, а не в админке. Для ZITADEL (ADR-007) применяем их через Terraform-провайдер или Management API из CI.

Конфиг `web` (адрес IdP, client id, project id, id GitHub-провайдера) не вшивается при сборке: образ один на stage и prod. Nginx отдаёт его файлом `config.js` из ConfigMap, значения собираются из домена окружения и живого IdP.

## Секреты

| Где | Что |
|---|---|
| GitHub Secrets | `KUBECONFIG`, PAT для чистки образов: фильтр по тегам не работает со встроенным `GITHUB_TOKEN` |
| K8s Secrets | пароли БД, БД IdP и RabbitMQ, `InternalApi__Key`, masterkey ZITADEL, учётка админа IdP, `imagePullSecret` для ghcr |

Общего ключа JWT нет: сервисы проверяют токен по публичным ключам IdP (JWKS). `Auth__Authority`, `Auth__Audience`, `Auth__MetadataAddress`, `Auth__RequireHttpsMetadata` в env сервисов из ConfigMap `auth`, не секреты.

У фронта нет client secret: вход через Authorization Code + PKCE, это публичный клиент.

Для push в ghcr используется встроенный `GITHUB_TOKEN`. В git секретов нет.

## Открытые вопросы

- Куда деплоим?
- Как применять настройки ZITADEL из репозитория: Terraform-провайдер vs Management API (ADR-007).
