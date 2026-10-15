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

На каждый PR в `dev` и `main`.

```mermaid
flowchart LR
  changes[changes] --> build[build + lint]
  build --> test[test]
  test --> docker[docker-build]
  changes -.->|изменённые сервисы| docker
```

| Job | Что делает | Область |
|---|---|---|
| `changes` | какие сервисы затронуты | |
| `build + lint` | `dotnet build`, `dotnet format --verify-no-changes`, анализаторы | всё решение |
| `test` | unit + integration | всё решение |
| `docker-build` | сборка образа без push | изменённые сервисы |

Выборочный прогон только для Docker.

Сервис считается изменённым, если менялись `src/<Сервис>/`, `src/Shared/` или `Directory.*.props`.

## CD

На тег `stage-*` или `v*`.

```mermaid
flowchart LR
  tag[tag] --> push[docker build + push]
  push --> apply[kubectl apply -k]
  apply --> check[rollout status]
```

- Образы: `ghcr.io/barmingeorge/shubcord-<сервис>:<sha>`.
- Собираются все три образа с одним `<sha>`: в кластере всегда согласованный набор версий. Слои кешируются, поэтому это дёшево.
- `kubectl rollout status` ждёт, пока поды пройдут readiness. Не прошли, значит job падает.
- Откат: перезапустить CD предыдущего тега.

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
| GitHub Secrets | `KUBECONFIG` |
| K8s Secrets | строки подключения к БД и RabbitMQ, ключ JWT, `imagePullSecret` для ghcr |

Для push в ghcr используется встроенный `GITHUB_TOKEN`. В репозитории секретов нет.

## Открытые вопросы

- Куда деплоим?
