# Требования к проекту

Проект должен соответствовать промышленным стандартам разработки микросервисных систем. Это исходный список требований. Как они закрыты в MVP — см. [`architecture.md`](architecture.md)

## 1. Стек и инфраструктура

| Область | Требование |
|---|---|
| Язык / фреймворк | C#, ASP.NET Core |
| Архитектура | Микросервисы (минимум 3), Docker + Kubernetes |
| Деплой | minikube (локально) или Яндекс Облако (опционально) |
| Очереди | RabbitMQ + MassTransit |
| Конфигурация | env-переменные, секреты вне репозитория |
| Логи | Serilog → stdout (JSON) → Vector → VictoriaLogs ([ADR-007](adr/infra/007-logging.md), вместо ELK по согласованию с курсом) |
| Метрики | Prometheus (`/metrics`) |
| Трассировки | OpenTelemetry → Jaeger |
| CI/CD | GitHub Actions / GitLab CI (`build, test, lint, docker, deploy`) |

## 2. Сервисы

| Сервис | Ответственность |
|---|---|
| **WebAPI (REST)** | CRUD, публикация событий в RabbitMQ, аутентификация (JWT / OAuth / др.) |
| **Worker** | Фоновая обработка из очереди, периодические задачи, idempotency, lease-блокировки |
| **SignalR** | Real-time уведомления клиентам |

## 3. Общие требования к сервисам

- Контейнеризация: `Dockerfile` + K8s-манифесты.
- HTTP на `0.0.0.0:80`, endpoints `health` / `readiness`.
- Конфигурация из env (DB, MQ, telemetry, feature flags).
- Логи в stdout (Serilog, JSON, `correlationId`, `traceId`).
- Метрики Prometheus, трассировки OpenTelemetry.
- Unit- и интеграционные тесты.

## 4. База данных

- Любая БД (например, MongoDB).
- Минимальная схема: `Users`, `Tasks/Jobs`, `Events/Logs`.
- Индексы для частых запросов (описать в отчёте).
- Транзакции / атомарность при необходимости.
- State management: `status`, `attempts`, `lastUpdated`; lease-механизм для Worker.

## 5. Очереди (RabbitMQ + MassTransit)

- Топология `exchange` / `queue` — в README.
- Обработка ошибок: `retry`, `DLQ`, `poison-messages`.
- Сценарии:
  - события создания / обновления;
  - асинхронные задачи;
  - нотификации SignalR.

## 6. Телеметрия

| Канал | Требование |
|---|---|
| Метрики | HTTP duration, success / error, queue lengths, job durations, кастомные (`shubcord_outbox_pending`) |
| Логи | Уровни, `correlationId`, `traceId`; конфигурация сбора логов в отчёте |
| Трассировки | Propagation через HTTP, RabbitMQ, SignalR; пример трассы `WebAPI → Worker → DB` |

## 7. CI/CD

- **CI:** сборка, тесты, линтеры, статический анализ; каждый PR проходит CI.
- **CD:** деплой в minikube или Яндекс Облако (`build → push → apply K8s`); Helm / kustomize — опционально.
- **Pipeline:** `build, test, lint, docker-build, push, deploy`.
- Секреты — через CI / K8s Secrets.
- Документация: локальный запуск (`make` / scripts).

## 8. Тестирование

| Уровень | Требование |
|---|---|
| Unit | Бизнес-логика (> 60% покрытия) |
| Integration | REST endpoints, RabbitMQ publisher / consumer, БД |
| E2E (опц.) | `API → Worker → БД + SignalR` |

## 9. Безопасность

- Аутентификация и авторизация (JWT, OAuth или др.).
- Валидация входных данных.
- Глобальный middleware для обработки исключений.
- Rate limiting (опц.).
- Секреты через K8s Secrets / CI.
