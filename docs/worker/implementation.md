# worker: как устроен

`worker` слушает очередь `shubcord-worker`, идемпотентно обновляет read-модель
и владеет схемой `read_model`. Пользовательских HTTP-запросов нет: только
`/health` и `/ready`.

Система целиком — [architecture.md](../architecture.md), таблицы и правила
проекций — [db.md](../db.md#read-модель-read_model), топология очередей —
[messaging/api.md](../messaging/api.md).

## Состав

```mermaid
flowchart TD
    host[worker.Host] --> infra[worker.Infrastructure]
    infra --> app[worker.Application]
    infra --> contracts[shubcord.Contracts]
    app --> contracts
```

- `worker.Host` — вход, health, OpenTelemetry, режим `--prepare-deployment`.
- `worker.Infrastructure` — MassTransit, Npgsql, миграции, SQL.
- `worker.Application` — сценарии проекций и правила идемпотентности. Знает
  только порты `IProjectionStore`/`IProjectionWriter`, без Npgsql и MassTransit.
- `shubcord.Contracts` — события и `MessagingTopology`.

## Обработка события

```mermaid
sequenceDiagram
    participant MQ as RabbitMQ
    participant W as worker
    participant DB as PostgreSQL

    MQ->>W: событие
    W->>DB: BEGIN
    W->>DB: advisory lock + чтение состояния
    W->>DB: upsert проекций и журнала
    W->>DB: COMMIT
    W-->>MQ: ACK
```

- ACK только после COMMIT. При ошибке MassTransit делает короткие повторы
  (200 мс, 1 с, 3 с, 5 с) прямо в обработчике, чтобы не занимать слот на
  минуты. Длинный бэкофф (15 с, 30 с, 1 мин, 2 мин) включается через
  `RabbitMq:DelayedRedelivery` и отложенную повторную доставку; она требует
  плагина `rabbitmq_delayed_message_exchange` на брокере. Если параметр
  выключен, после коротких повторов событие уходит в `shubcord-worker_error`.
- Неверный конверт (`EventVersion != 1`, пустой `EventId`) даёт
  `NotSupportedException` без повторов.
- Один вызов `InTransactionAsync` — ровно одно событие.
- `/health` — живость процесса. `/ready` проверяет доступность `read_model`
  и состояние шины MassTransit: если RabbitMQ отвалился, под перестаёт быть
  готовым.

## Идемпотентность

- Сообщения: advisory-lock по `message_id` сериализует даже первую доставку,
  `message_state.revision` отбрасывает повторы и старые события, счётчики
  меняются только на разницу.
- Членство: advisory-lock по паре `(server_id, user_id)`, порядок задаёт
  `membership_state` (`occurred_at`, затем `is_member`, затем `event_id`).
- Журнал: `event_id` — первичный ключ, запись через `ON CONFLICT DO NOTHING`.

Поэтому worker можно масштабировать несколькими репликами.

## SQL

Тексты лежат в `Persistence/SqlStatements/*.sql` (embedded, по одному statement).
`SqlResources` кэширует их, `SqlParameters` сверяет `@параметры` с реестром
типов до запроса в БД, мультизапросы идут через `NpgsqlBatch`.

ORM не используется: нужны `pg_advisory_xact_lock`, условный upsert и батчи —
EF Core всё равно потребовал бы raw SQL, но добавил бы `DbContext`.

## Миграции и выкат

Обычный запуск схему не меняет. `--prepare-deployment` (Helm Job
`migrate-worker`) объявляет топологию RabbitMQ и применяет embedded-миграции
под advisory-lock, история — в `read_model.__worker_migrations_history`.
Первая миграция создаёт схему, принимает старые таблицы `app` и сеет проекции
из `public`. Порядок выката — [deploy.md](../deploy.md), решения —
[ADR-015](../adr/backend/015-read-model-ownership.md),
[ADR-007](../adr/backend/007-migrations.md).

## Что осталось за рамками передачи схемы

Этот этап передаёт Worker владение схемой `read_model`, но не переводит все
UI-чтения App на проекции. Счётчики каналов и журнал сервера уже читаются из
`read_model`, а списки серверов, участников, сообщений и приглашений по-прежнему
идут через `AppDbContext` по `public`. Перевод этих запросов на актуальные
проекции относится к задаче SHU-36 и выполняется отдельно, сохраняя проверки
доступа по write-модели.
