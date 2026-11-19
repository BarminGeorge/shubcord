# Shubcord — схема базы данных

Схема описывает физическое хранение [write-модели и read-модели](models.md).
Основная PostgreSQL общая для `app` и `worker`, но данные разделены по
владельцам и схемам:

| Схема | Владелец | Кто пишет | Кто читает |
|---|---|---|---|
| `public` | `app` | `app` | `app` |
| `read_model` | `worker` | `worker` по событиям | `app` через read-эндпоинты |

`read_model` не содержит внешних ключей на `public`: это отдельная проекция,
а не продолжение операционной модели. Ссылки между схемами — логические, по ID.
`app` не пишет в `read_model`; `worker` не читает таблицы `app`.

## Диаграмма

### Схема `public` — write-модель и outbox

```mermaid
erDiagram
    user_profile {
        uuid id PK
        varchar(255) issuer
        varchar(255) subject
        varchar(64) display_name
        timestamptz created_at
    }
    server {
        uuid id PK
        uuid owner_id FK
        varchar(100) name
        timestamptz created_at
    }
    server_member {
        uuid server_id PK
        uuid user_id PK
        timestamptz joined_at
    }
    channel {
        uuid id PK
        uuid server_id FK
        varchar(100) name
        uuid created_by FK
        timestamptz created_at
    }
    invite {
        uuid id PK
        uuid server_id FK
        uuid created_by FK
        varchar(255) code UK
        timestamptz created_at
        timestamptz expires_at
    }
    message {
        uuid id PK
        uuid server_id FK
        uuid channel_id FK
        uuid author_id FK
        text body
        timestamptz created_at
        timestamptz edited_at
        timestamptz deleted_at
        int revision
    }
    outbox_state {
        uuid outbox_id PK
        uuid lock_id
        bytea row_version
        timestamptz created
        timestamptz delivered
        bigint last_sequence_number
    }
    outbox_message {
        bigint sequence_number PK
        timestamptz enqueue_time
        timestamptz sent_time
        text headers
        text properties
        uuid outbox_id FK
        uuid message_id
        varchar(256) content_type
        text message_type
        text body
        uuid conversation_id
        uuid correlation_id
        uuid initiator_id
        uuid request_id
        timestamptz expiration_time
    }

    user_profile ||--o{ server : owns
    user_profile ||--o{ server_member : joins
    server ||--o{ server_member : has
    server ||--o{ channel : contains
    server ||--o{ invite : provides
    server ||--o{ message : scopes
    user_profile ||--o{ channel : creates
    user_profile ||--o{ invite : creates
    channel ||--o{ message : contains
    user_profile ||--o{ message : authors
    outbox_state ||--o{ outbox_message : contains
```

### Схема `read_model` — проекции Worker

```mermaid
erDiagram
    server_event {
        uuid event_id PK
        uuid server_id
        timestamptz occurred_at
        server_event_type type
        uuid actor_id
        uuid channel_id
        jsonb payload
    }
    message_state {
        uuid message_id PK
        uuid server_id
        uuid channel_id
        int revision
        bool is_deleted
        timestamptz updated_at
    }
    channel_message_counter {
        uuid channel_id PK
        uuid server_id
        bigint total_count
        bigint active_count
    }
```

Связи read-модели с `public` логические, физических FK между схемами нет:

| `read_model` | `public` |
|---|---|
| `server_event.server_id` | `server.id` |
| `server_event.channel_id` | `channel.id` |
| `server_event.actor_id` | `user_profile.id` |
| `message_state.message_id` | `message.id` |
| `message_state.server_id` | `server.id` |
| `message_state.channel_id` | `channel.id` |
| `channel_message_counter.channel_id` | `channel.id` |
| `channel_message_counter.server_id` | `server.id` |

`server_event_type` — enum в схеме `read_model`; содержит значения:

- `server_created`;
- `channel_created`;
- `invite_created`;
- `member_joined`;
- `member_left`;
- `message_edited`;
- `message_deleted`.

`message_created` в журнал не пишется: создание сообщения обновляет только
счётчики. Тексты сообщений в журнал не попадают.

## Write-модель (`public`)

| Таблица | Ключ | Индексы | Назначение |
|---|---|---|---|
| `user_profile` | `id` | `ux_user_profile_issuer_subject` — unique `(issuer, subject)` | Профиль пользователя. Паролей и сессий нет, их хранит `auth` |
| `server` | `id` | `ix_server_owner_id` | Сервер и его владелец |
| `server_member` | `(server_id, user_id)` | `ix_server_member_user_id` | Членство пользователя на сервере |
| `channel` | `id` | `ux_channel_server_id_name` — unique `(server_id, name)`; `ix_channel_server_id_created_at_id` | Канал. Сортировка по `(created_at, id)` |
| `invite` | `id` | `ux_invite_code` — unique `(code)`; `ix_invite_server_id` | Приглашение. Действует, пока `now < expires_at` |
| `message` | `id` | `ix_message_channel_id_created_at_id`; `ix_message_server_id`; `ix_message_author_id` | Сообщение и tombstone |

Особенности:

- `server.owner_id` — единственный признак владельца. Отдельного флага в
  `server_member` нет.
- `message.body` может быть `null` только у удалённого сообщения; удаление
  оставляет строку (tombstone).
- `message.revision` — `IsConcurrencyToken` в EF Core. По нему проверяется
  `expectedRevision` при правке и удалении.
- `invite.code` уникален и хранится открыто: код нужен для входа и показа в
  журнале. Лимита использований, отзыва и `max_uses` в MVP нет.
- `message` больше не хранит ключ идемпотентности. Повтор `POST .../messages`
  обрабатывается на уровне API по [ADR-012](adr/backend/012-message-idempotency.md).

## Outbox (`public`)

Событие пишется в outbox в одной транзакции с бизнес-данными. Публикацию
выполняет штатный outbox delivery service MassTransit, а не наш код: мы
включаем EF-outbox у `DbContext` и настраиваем delivery service, свою очередь
публикации и lease-логику не пишем. Outbox читает только delivery service в
`app`.

Физически MassTransit включает в модель `DbContext` таблицы `OutboxMessage`,
`OutboxState` и `InboxState`; в ER показаны outbox-таблицы в snake_case:
`outbox_message`, `outbox_state`, ключевые поля. Их DDL не пишем вручную:
сущности MassTransit включаются в модель `DbContext`, миграции создаёт EF.
MassTransit сам блокирует `OutboxState` (`LockId`, `RowVersion`), публикует
сообщения из `OutboxMessage` и отмечает `Delivered` / `LastSequenceNumber`.
Своих `locked_by`, `locked_until` и `published_at` мы не добавляем. При
нескольких репликах `app` каждая запускает delivery service, а MassTransit
разводит их через блокировку `OutboxState`; свой лидер-выбор мы не пишем.

`InboxState` MassTransit создаёт как часть модели `OutboxMessage`: у сообщения
есть необязательные `InboxMessageId` и `InboxConsumerId`. `app` не регистрирует
inbox-consumer и не использует эту таблицу; она нужна сервису, который включает
inbox-consumer. Read-модель защищается от повторов по `event_id` и `revision`,
а не общей inbox-таблицей.

Таблица `public.idempotency_cache` создаётся библиотекой
`Microsoft.Extensions.Caching.Postgres` для ADR-012. Это не доменная таблица,
её схема не входит в миграции `app`, поэтому в ER она не показана.

## Read-модель (`read_model`)

Read-модель строится Worker'ом по событиям и хранит производные данные,
которые дорого считать на каждом чтении. Она обновляется идемпотентно и может
отставать от `app`.

### `server_event` — журнал сервера

Append-only журнал. Строка создаётся один раз на транспортное событие.

| Поле | Что содержит |
|---|---|
| `event_id` | `eventId` из RabbitMQ. Первичный ключ и защита от повторов |
| `server_id` | Сервер, к которому относится событие |
| `occurred_at` | `occurredAt` события |
| `type` | Тип из `server_event_type` |
| `actor_id` | Кто выполнил действие |
| `channel_id` | Канал для событий канала и сообщений; иначе `null` |
| `payload` | Поля события, нужные для текста журнала |

`payload` по типам:

| `type` | `payload` |
|---|---|
| `server_created` | `{ "name": "..." }` |
| `channel_created` | `{ "name": "..." }` |
| `invite_created` | `{ "code": "...", "expiresAt": "..." }` |
| `member_joined` | `{ "inviteCode": "..." }`; `null`, если вход был без приглашения |
| `member_left` | `{}` |
| `message_edited` | `{ "messageId": "...", "revision": 2 }` |
| `message_deleted` | `{ "messageId": "...", "revision": 2 }` |

Имя автора и название канала в журнале `app` берёт из `user_profile` и
`channel` при чтении. Денормализовать их в `server_event` не нужно: переименования
в MVP нет, а тексты и тела сообщений в read-модель не попадают.

Индекс: `ix_server_event_server_id_occurred_at_event_id` на
`(server_id, occurred_at, event_id)` — для выборки журнала сервера и
сортировки по времени.

Правило записи: `INSERT ... ON CONFLICT (event_id) DO NOTHING`. Повторное или
запоздавшее событие не создаёт вторую строку журнала.

### `message_state` — версия сообщения для счётчиков

Таблица нужна, чтобы Worker не применил повтор или старое событие сообщения
дважды.

| Поле | Что содержит |
|---|---|
| `message_id` | ID сообщения. Первичный ключ |
| `server_id` | Сервер сообщения |
| `channel_id` | Канал сообщения |
| `revision` | Последняя применённая `Revision` |
| `is_deleted` | Сообщение удалено |
| `updated_at` | Когда применено последнее событие |

Правило: событие сообщения применяется, только если его `Revision` больше
`revision` в строке. Если строки ещё нет, она создаётся первым пришедшим
событием. Это защищает от повторов и перестановки `MessageCreated`,
`MessageEdited` и `MessageDeleted`.

Индекс: `ix_message_state_channel_id` на `(channel_id)`.

### `channel_message_counter` — счётчики сообщений

| Поле | Что содержит |
|---|---|
| `channel_id` | Канал. Первичный ключ |
| `server_id` | Сервер канала |
| `total_count` | Сколько сообщений создано в канале, включая tombstone |
| `active_count` | Сколько сообщений не удалено |

Индекс: `ix_channel_message_counter_server_id` на `(server_id)`.

Правила обновления (в одной транзакции с `message_state`):

- если по сообщению ещё нет `message_state`, событие создаёт её и увеличивает
  `total_count` на 1;
- `active_count` увеличивается на 1, если первое событие не `MessageDeleted`;
- `MessageCreated` для уже известного сообщения счётчики не меняет;
- `MessageEdited` счётчики не меняет;
- `MessageDeleted` для известного неудалённого сообщения уменьшает
  `active_count` на 1 и ставит `is_deleted`;
- `MessageDeleted`, пришедший первым, создаёт `message_state` с
  `is_deleted = true`, увеличивает `total_count` и не уменьшает `active_count`
  ниже нуля;
- повторное или старое событие, отброшенное по `revision`, счётчики не меняет.

`total_count` соответствует количеству сообщений в истории канала, включая
удалённые. `active_count` нужен для будущих фильтров и проверки, что удаление
учтено ровно один раз.

## Как это ложится на дизайн приложения

| Элемент интерфейса | Данные | Источник |
|---|---|---|
| Список серверов и каналов | Серверы, членства, каналы | Write-модель |
| История сообщений | `message` | Write-модель |
| «N сообщ.» в заголовке канала | `channel_message_counter.total_count` | Read-модель |
| Участники, владелец, «это вы» | `server_member`, `server`, `user_profile` | Write-модель |
| «Печатает» и онлайн | Соединения, подписки, presence | Память `realtime`, не БД |
| Журнал сервера | `server_event` | Read-модель |
| Непрочитанные каналы | Локальное состояние вкладки | В MVP не хранится в БД |
| Черновик и очередь отправки | Локальное состояние вкладки | В MVP не хранится в БД |

Дизайн экранов — [design/glaze](../design/glaze/README.md).
