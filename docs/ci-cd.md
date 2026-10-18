# CI/CD

GitHub Actions. Один репозиторий, три сервиса, три образа.

## Примерный репозиторий

```
src/
  Api/
  Worker/
  Realtime/
  Shared/      # контракты событий, общий код
deploy/
  base/        # k8s-манифесты
  stage/       # kustomize overlay
  prod/        # kustomize overlay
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

- PR без зелёного CI не мержится.
- Тег на `dev` выкатывает на stage, тег на `main` выкатывает в prod.

## CI

На каждый PR в `dev` и `main`. Всё гоняем только по затронутым проектам.

```mermaid
flowchart LR
  diff[git diff] --> affected[dotnet-affected]
  affected -->|затронутые проекты| build[build + lint]
  build --> test[test]
  test --> docker[docker-build]
```

| Job | Что делает |
|---|---|
| `affected` | список затронутых проектов |
| `build + lint` | `dotnet build`, `dotnet format --verify-no-changes`, анализаторы |
| `test` | unit + integration |
| `docker-build` | сборка образа без push |

Каждый job запускается matrix по списку из `affected`, проекты идут параллельно. `test` берёт из списка только тестовые проекты, `docker-build` только сервисы.

### Как определяется затронутое

1. `git diff` с базовой веткой PR даёт изменённые файлы.
2. Файл относится к проекту, в папке которого лежит.
3. Добавляются все проекты, которые зависят от изменённых через `ProjectReference`, в том числе тестовые.

Граф зависимостей читается из `.csproj` утилитой `dotnet-affected`, руками его не поддерживаем.

| Изменилось | Затронуто |
|---|---|
| `src/Api/` | `Api`, `Api.Tests` |
| `src/Shared/` | все сервисы и их тесты |
| `Directory.*.props` | всё |
| `global.json`, `.github/workflows/` | всё, отдельной проверкой: `dotnet-affected` про них не знает |

Сервисы общаются через RabbitMQ, а не через `ProjectReference`. Связь видна только через контракты событий, поэтому **контракты событий лежат только в `Shared`**.

## CD

На тег `stage-*` или `v*`.

```mermaid
flowchart LR
  tag[tag] --> push[docker build + push]
  push --> apply[kubectl apply -k]
  apply --> check[rollout status]
```

- Образы: `ghcr.io/barmingeorge/shubcord-<сервис>`, теги `<sha>` и git-тег (`stage-12`, `v1.3.0`).
- Собираются все три образа с одним `<sha>`: в кластере всегда согласованный набор версий. Слои кешируются в кеше GitHub Actions, поэтому это дёшево.
- `kubectl rollout status` ждёт, пока поды пройдут readiness. Не прошли, значит job падает.
- Откат: перезапустить CD предыдущего тега.

## Чистка образов

Workflow по расписанию на `snok/container-retention-policy`, по всем трём образам.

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

Один кластер, окружения разделены namespace. Отличия задаются в overlay: реплики, ресурсы, домен.

## Секреты

| Где | Что |
|---|---|
| GitHub Secrets | `KUBECONFIG`, PAT для чистки образов: фильтр по тегам не работает со встроенным `GITHUB_TOKEN` |
| K8s Secrets | строки подключения к БД и RabbitMQ, ключ JWT, `imagePullSecret` для ghcr |

Для push в ghcr используется встроенный `GITHUB_TOKEN`. В репозитории секретов нет.

## Открытые вопросы

- Куда деплоим?
