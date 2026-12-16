# Shubcord — схема базы данных

Схема описывает физическое хранение [write-модели и read-модели](models.md).
Основная PostgreSQL общая для `app` и `worker`, но данные разделены по
владельцам и схемам:

| Схема | Владелец | Кто пишет | Кто читает |
|---|---|---|---|
| `public` | `app` | `app` | `app` — команды, internal API, `/me` |
| `read_model` | `worker` | `worker` по событиям | `app` через read-эндпоинты |

`read_model` не содержит внешних ключей на `public`: это отдельная проекция,
а не продолжение операционной модели. Ссылки между схемами — логические, по ID.
Схему `read_model` создаёт и мигрирует только Worker. App применяет только
миграции `public` и читает `read_model` напрямую. Работающий Worker обновляет
проекции по событиям. При первом выкате миграция Worker заполняет их из
write-модели.

Все UI-чтения идут из `read_model`. Write-модель (`public`) используется
только для команд (проверка прав, бизнес-правила), internal API (актуальное
состояние для `realtime`) и `GET /api/v1/me` (профиль создаётся синхронно).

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

### Схема `read_model` — проекции для UI

```mermaid
erDiagram
    user_server {
        uuid user_id PK
        uuid server_id PK
        varchar(100) server_name
        timestamptz joined_at
    }
    server_channel {
        uuid channel_id PK
        uuid server_id
        varchar(100) channel_name
        timestamptz created_at
        bigint total_count
        bigint active_count
    }
    server_member_view {
        uuid server_id PK
        uuid user_id PK
        varchar(64) display_name
        bool is_owner
        timestamptz joined_at
    }
    channel_message {
        uuid message_id PK
        uuid channel_id
        uuid server_id
        uuid author_id
        varchar(64) author_display_name
        text body
        timestamptz created_at
        timestamptz edited_at
        timestamptz deleted_at
        int revision
    }
    server_invite {
        uuid invite_id PK
        uuid server_id
        uuid created_by
        varchar(64) creator_display_name
        timestamptz created_at
        timestamptz expires_at
    }
    server_journal_entry {
        uuid event_id PK
        uuid server_id
        timestamptz occurred_at
        server_event_type type
        uuid actor_id
        varchar(64) actor_display_name
        uuid channel_id
        varchar(100) channel_name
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
```

Логические ссылки read-модели на `public` (физических FK между схемами нет):

| `read_model` | `public` |
|---|---|
| `user_server.user_id` | `user_profile.id` |
| `user_server.server_id` | `server.id` |
| `server_channel.channel_id` | `channel.id` |
| `server_channel.server_id` | `server.id` |
| `server_member_view.server_id` | `server.id` |
| `server_member_view.user_id` | `user_profile.id` |
| `channel_message.message_id` | `message.id` |
| `channel_message.channel_id` | `channel.id` |
| `channel_message.server_id` | `server.id` |
| `channel_message.author_id` | `user_profile.id` |
| `server_invite.invite_id` | `invite.id` |
| `server_invite.server_id` | `server.id` |
| `server_invite.created_by` | `user_profile.id` |
| `server_journal_entry.server_id` | `server.id` |
| `server_journal_entry.channel_id` | `channel.id` |
| `server_journal_entry.actor_id` | `user_profile.id` |
| `message_state.message_id` | `message.id` |
| `message_state.server_id` | `server.id` |
| `message_state.channel_id` | `channel.id` |

`server_event_type` — enum в схеме `read_model`; содержит значения:

- `server_created`;
- `channel_created`;
- `invite_created`;
- `member_joined`;
- `member_left`;
- `message_edited`;
- `message_deleted`.

`message_created` в журнал не пишется: создание сообщения обновляет только
проекцию сообщений и счётчики. Тексты сообщений в журнал не попадают.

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
- Ожидаемые конфликты записи (unique constraint, concurrency token) возвращаются
  из `IUnitOfWork` как `Result`-ошибки (`PersistenceConflictError` /
  `ConcurrencyConflictError`), а не исключения. Доменная ошибка выбирается
  централизованно по `PersistenceConstraint`. Маловероятные гонки (коллизия кода
  приглашения, повторный `join`, одновременное создание профиля, правка или
  удаление одного сообщения) не ретраятся и не перечитываются: конфликт
  возвращается клиенту ошибкой. Исключения остаются для неожиданных сбоев и
  обрабатываются middleware в WebAPI.

Write-модель используется для:

- **Команд**: проверка прав, бизнес-правила, запись данных и outbox.
- **Internal API** (`/internal/v1/...`): актуальное состояние для `realtime`.
  Eventual consistency read-модели не подходит для проверки членства
  и отзыва доступа.
- **`GET /api/v1/me`**: профиль создаётся синхронно при первом JWT,
  PK lookup по UUID не требует read-проекции.

## Outbox (`public`)

Событие пишется в outbox в одной транзакции с бизнес-данными. Публикацию
выполняет штатный outbox delivery service MassTransit, а не наш код: мы
включаем EF-outbox у `DbContext` и настраиваем delivery service, свою очередь
публикации не создаём. Outbox читает только delivery service в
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

Read-модель строится Worker'ом по событиям и хранит денормализованные проекции,
оптимизированные под UI-экраны. Каждая проекция отвечает конкретному экрану
и читается одним запросом без JOIN. Read-модель обновляется идемпотентно и может
отставать от `app`.

### `user_server` — мои серверы

Проекция для экрана «список серверов» в левой панели.

| Поле | Что содержит |
|---|---|
| `user_id` | ID пользователя. Часть составного PK |
| `server_id` | ID сервера. Часть составного PK |
| `server_name` | Денормализованное имя сервера |
| `joined_at` | Когда пользователь вступил |

Ключ: `(user_id, server_id)`.

Индекс: покрывающий PK достаточен — запрос всегда `WHERE user_id = ?`.

Правила обновления:

- `ServerCreated`: создаёт строку для владельца с `server_name` из события.
- `MemberJoined`: создаёт строку для вступившего пользователя.
  `INSERT ... ON CONFLICT DO NOTHING`.
- `MemberLeft`: удаляет строку пользователя. `DELETE WHERE user_id = ? AND server_id = ?`.

Worker сохраняет последнее событие для пары `(server_id, user_id)` в
`membership_state`. Состояние выхода остаётся в этой таблице, чтобы
запоздалое событие вступления не восстановило членство.

### `server_channel` — каналы сервера

Проекция для экрана «список каналов» во второй колонке. Включает счётчики
сообщений, чтобы показать «N сообщ.» без отдельного запроса.

| Поле | Что содержит |
|---|---|
| `channel_id` | ID канала. Первичный ключ |
| `server_id` | ID сервера |
| `channel_name` | Имя канала |
| `created_at` | Когда создан (для сортировки) |
| `total_count` | Сколько сообщений создано, включая tombstone |
| `active_count` | Сколько сообщений не удалено |

Индекс: `ix_server_channel_server_id_created_at` на
`(server_id, created_at, channel_id)` — для выборки каналов сервера
в порядке создания.

Правила обновления:

- `ServerCreated`: создаёт строку для канала `#общее` с `total_count = 0`,
  `active_count = 0`.
- `ChannelCreated`: создаёт строку канала.
  `INSERT ... ON CONFLICT (channel_id) DO NOTHING`.
- Счётчики обновляются в одной транзакции с `message_state` по правилам
  из [раздела `message_state`](#message_state--версия-сообщения-для-счётчиков).

Если событие сообщения приходит раньше события канала, Worker создаёт строку
сразу со счётчиками. Имя канала и время его создания заполняются при получении
`ServerCreated` или `ChannelCreated`.

### `server_member_view` — участники сервера

Проекция для экрана «участники» в правой панели.

| Поле | Что содержит |
|---|---|
| `server_id` | ID сервера. Часть составного PK |
| `user_id` | ID пользователя. Часть составного PK |
| `display_name` | Денормализованное имя пользователя |
| `is_owner` | Является ли владельцем сервера |
| `joined_at` | Когда вступил |

Ключ: `(server_id, user_id)`.

Индекс: покрывающий PK достаточен — запрос всегда `WHERE server_id = ?`.

Правила обновления:

- `ServerCreated`: создаёт строку для владельца с `is_owner = true`.
  `display_name` берётся из `actorId` события; Worker определяет имя
  по `actorId` из данных события.
- `MemberJoined`: создаёт строку с `is_owner = false`.
  `INSERT ... ON CONFLICT DO NOTHING`.
- `MemberLeft`: удаляет строку. `DELETE WHERE server_id = ? AND user_id = ?`.

Откуда Worker берёт `display_name` при создании строки: из полей события.
Контракты событий `ServerCreated` и `MemberJoined` расширяются полем
`actorDisplayName`. Переименования в MVP нет, поэтому имя стабильно.

### `channel_message` — история сообщений

Проекция для экрана «чат». Содержит все данные, нужные для отображения
сообщения, без JOIN к `user_profile`.

| Поле | Что содержит |
|---|---|
| `message_id` | ID сообщения. Первичный ключ |
| `channel_id` | ID канала |
| `server_id` | ID сервера |
| `author_id` | ID автора |
| `author_display_name` | Денормализованное имя автора |
| `body` | Текст сообщения; `null` у tombstone |
| `created_at` | Когда создано |
| `edited_at` | Когда отредактировано; `null`, если не редактировалось |
| `deleted_at` | Когда удалено; `null`, если не удалено |
| `revision` | Текущая версия |

Индекс: `ix_channel_message_channel_id_created_at` на
`(channel_id, created_at DESC, message_id DESC)` — для курсорной пагинации
истории канала.

Правила обновления:

- `MessageCreated`: вставляет строку с `revision` из события.
  `INSERT ... ON CONFLICT (message_id) DO NOTHING`.
- `MessageEdited`: обновляет `body`, `edited_at`, `revision`. Применяется
  только если `revision` события больше текущей.
- `MessageDeleted`: ставит `body = null`, `deleted_at`, `revision`.
  Применяется только если `revision` события больше текущей.

`author_display_name` берётся из полей события. Переименования в MVP нет.

### `server_invite` — приглашения сервера

Проекция для экрана «приглашения» (только для владельца). Код приглашения
не включён: эндпоинт возвращает приглашения без кодов.

| Поле | Что содержит |
|---|---|
| `invite_id` | ID приглашения. Первичный ключ |
| `server_id` | ID сервера |
| `created_by` | ID создателя |
| `creator_display_name` | Денормализованное имя создателя |
| `created_at` | Когда создано |
| `expires_at` | Когда истекает |

Индекс: `ix_server_invite_server_id` на `(server_id)`.

Правила обновления:

- `InviteCreated`: вставляет строку.
  `INSERT ... ON CONFLICT (invite_id) DO NOTHING`.

### `server_journal_entry` — журнал сервера

Append-only журнал. Строка создаётся один раз на транспортное событие.
В отличие от прежней `server_event`, имена актора и канала денормализованы.

| Поле | Что содержит |
|---|---|
| `event_id` | `eventId` из RabbitMQ. Первичный ключ и защита от повторов |
| `server_id` | Сервер, к которому относится событие |
| `occurred_at` | `occurredAt` события |
| `type` | Тип из `server_event_type` |
| `actor_id` | Кто выполнил действие |
| `actor_display_name` | Денормализованное имя актора |
| `channel_id` | Канал для событий канала и сообщений; иначе `null` |
| `channel_name` | Денормализованное имя канала; `null`, если нет `channel_id` |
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

Индекс: `ix_server_journal_entry_server_id_occurred_at` на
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

Правила обновления счётчиков (в одной транзакции с `message_state`):

- если по сообщению ещё нет `message_state`, событие создаёт её и увеличивает
  `server_channel.total_count` на 1;
- `server_channel.active_count` увеличивается на 1, если первое событие не `MessageDeleted`;
- `MessageCreated` для уже известного сообщения счётчики не меняет;
- `MessageEdited` счётчики не меняет;
- `MessageDeleted` для известного неудалённого сообщения уменьшает
  `server_channel.active_count` на 1 и ставит `is_deleted`;
- `MessageDeleted`, пришедший первым, создаёт `message_state` с
  `is_deleted = true`, увеличивает `total_count` и не уменьшает `active_count`
  ниже нуля;
- повторное или старое событие, отброшенное по `revision`, счётчики не меняет.

`total_count` соответствует количеству сообщений в истории канала, включая
удалённые. `active_count` нужен для будущих фильтров и проверки, что удаление
учтено ровно один раз.

## Как это ложится на дизайн приложения

| Элемент интерфейса | Данные | Источник | Таблица |
|---|---|---|---|
| Список серверов | Имена серверов, членства | Read-модель | `user_server` |
| Каналы и «N сообщ.» | Каналы, счётчики | Read-модель | `server_channel` |
| Участники, владелец, «это вы» | Имена, `is_owner` | Read-модель | `server_member_view` |
| История сообщений | Сообщения с именем автора | Read-модель | `channel_message` |
| Журнал сервера | События с именами | Read-модель | `server_journal_entry` |
| Приглашения (для владельца) | Приглашения без кодов | Read-модель | `server_invite` |
| Мой профиль | `display_name`, `id` | Write-модель | `user_profile` |
| «Печатает» и онлайн | Соединения, подписки | Память `realtime` | Не БД |
| Непрочитанные каналы | Локальное состояние | В MVP не хранится | — |
| Черновик и очередь отправки | Локальное состояние | В MVP не хранится | — |

Дизайн экранов — [design/glaze](../design/glaze/README.md).

## Какие события обрабатывает Worker

Для полного CQRS Worker получает **все** события, а не только события
сообщений.

| Событие | Какие проекции обновляет |
|---|---|
| `ServerCreated` | `user_server`, `server_member_view`, `server_channel`, `server_journal_entry` |
| `ChannelCreated` | `server_channel`, `server_journal_entry` |
| `InviteCreated` | `server_invite`, `server_journal_entry` |
| `MemberJoined` | `user_server`, `server_member_view`, `server_journal_entry` |
| `MemberLeft` | `user_server`, `server_member_view`, `server_journal_entry` |
| `MessageCreated` | `channel_message`, `server_channel` (счётчики), `message_state` |
| `MessageEdited` | `channel_message`, `server_journal_entry` |
| `MessageDeleted` | `channel_message`, `server_channel` (счётчики), `server_journal_entry`, `message_state` |

## Расширение контрактов событий

Для денормализации в read-проекциях Worker должен получать имена пользователей
и каналов из событий, а не читать `public`. Контракты транспортных событий
расширяются:

| Событие | Новые поля |
|---|---|
| Все восемь | `actorDisplayName` |
| `ServerCreated` | `defaultChannelId`, `channelName` (имя канала `#общее`) |
| `MemberJoined` | `serverName`, `userDisplayName` |
| `MemberLeft` | `userDisplayName` |
| `MessageCreated`, `MessageEdited`, `MessageDeleted` | `authorDisplayName`, `channelName` |

Имена нужны только для записи в read-модель. Переименования в MVP нет,
поэтому имена стабильны и не требуют механизма обновления. При появлении
переименования в будущем потребуется пересборка проекций.

## Периодические задачи Worker

В `read_model.jobs` одна строка на расписание. Первичный ключ `name` обслуживает
захват и завершение по имени. `attempts` считает все захваты, включая повторные,
`last_updated` хранит время последнего изменения состояния. Для проверки выполните

```sql
SELECT name, status, attempts, last_updated, next_run, lease_until FROM read_model.jobs;
```

После запуска ожидается `succeeded` и пустой `lease_until`. При ошибке задача
переходит в `failed` на минуту. При остановке процесса с состоянием `running`
другая реплика подберёт задачу после истечения аренды.
[Как устроена сверка](adr/backend/016-counter-reconciliation.md).
