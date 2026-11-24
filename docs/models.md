# Модели данных и события

`app` — единственный источник истины для серверов, каналов, участников,
приглашений и сообщений. Здесь описано, как соотносятся write-модель,
производные read-модели и доменные события.

Это **полный CQRS**: все UI-чтения идут из отдельной read-модели
(схема `read_model`), которую Worker строит по событиям. Write-модель
(`public`) используется только для команд (проверка прав, бизнес-правила),
internal API (актуальное состояние для `realtime`) и `GET /api/v1/me`.

Физическая схема таблиц, индексов и read-модели — [db.md](db.md).

## Термины

| Понятие | Что это |
|---|---|
| Write-модель | Операционные таблицы `app`: `Server`, `ServerMember`, `Channel`, `Message`, `Invite`, `UserProfile` |
| Доменное событие | Факт изменения агрегата в памяти приложения, например `MessageCreated` |
| Outbox | Таблица в БД `app`, куда событие пишется в одной транзакции с бизнес-данными |
| Read-модель | Денормализованные проекции для UI-экранов, которые обновляются Worker по событиям: список серверов, каналы, участники, история сообщений, журнал, приглашения |
| Транспортное сообщение | Событие в RabbitMQ с конвертом `eventId`, `eventVersion`, `occurredAt`, `actorId` |

Доменное событие и транспортное сообщение — не одно и то же. Домен поднимает
событие внутри процесса; в RabbitMQ уходит отдельный контракт, описанный в
[messaging/api.md](messaging/api.md).

## Кто владеет какими данными

| Данные | Где хранятся | Кто пишет | Кто читает |
|---|---|---|---|
| Серверы, каналы, участники, приглашения, сообщения | PostgreSQL, схема `public`, write-модель | `app` | `app` — команды и internal API |
| Денормализованные проекции для UI | PostgreSQL, схема `read_model`, read-модель | Worker по событиям | `app` через read-эндпоинты |
| Соединения, подписки, онлайн и «печатает» | Память realtime | realtime | realtime |
| Бизнес-данные для realtime | Не хранятся | — | Читаются из `app` через внутренний API и REST |

Realtime не владеет бизнес-данными и не заменяет read-модель: источник истины
для него — `app`. Подробности — [domain.md](domain.md) и
[realtime/api.md](realtime/api.md).

## Общая схема

```mermaid
flowchart LR
    spa[SPA]

    subgraph app[app]
        api[HTTP API]
        commands[Команды и домен]
        queries[Read-эндпоинты]
        publisher[MassTransit outbox delivery]
    end

    subgraph appdb[PostgreSQL app]
        state[(Write-модель)]
        outbox[(Outbox)]
    end

    mq[(RabbitMQ)]

    subgraph consumers[Асинхронные потребители]
        worker[Worker]
        realtime[realtime]
    end

    readmodel[(Производные таблицы Worker)]

    spa -->|REST-команды| api
    api --> commands
    commands -->|одна транзакция| state
    commands -->|одна транзакция| outbox
    spa -->|REST-чтение| queries
    queries --> readmodel
    outbox --> publisher
    publisher --> mq
    mq --> worker
    mq --> realtime
    worker --> readmodel
    realtime -.->|SignalR| spa
```

- Команда меняет только свой агрегат и в той же транзакции пишет событие в outbox.
- Outbox публикует встроенный delivery service MassTransit; свой publisher мы
  не пишем. Публикация идёт строго после commit, поэтому событие не теряется
  при падении процесса.
- Worker и realtime — независимые потребители. Worker строит все read-проекции
  для UI-экранов. Ошибка обработки события не откатывает команду и не
  возвращается клиенту.

## Путь команды

```mermaid
sequenceDiagram
    participant C as SPA
    participant A as app HTTP
    participant D as Domain
    participant DB as PostgreSQL
    participant P as MassTransit outbox delivery
    participant M as RabbitMQ
    participant W as Worker
    participant R as realtime

    C->>A: POST /api/v1/... (команда)
    A->>D: загрузить агрегат и вызвать метод
    D-->>A: Result и DomainEvents
    A->>DB: BEGIN, состояние и outbox, COMMIT
    A-->>C: 200/201 или код ошибки
    P->>DB: взять OutboxMessage
    P->>M: publish
    M-->>P: ok
    P->>DB: отметить Delivered
    M-->>W: событие
    M-->>R: событие
    W->>W: обновить read-модель идемпотентно
    R-->>C: SignalR или REST-перечитывание
```

Клиент получает ответ команды до того, как Worker и realtime обработают
событие. Производные данные могут отставать на короткое время.

## Согласованность

- **Внутри `app`** — сильная согласованность: состояние и outbox пишутся одной
  транзакцией, последующий REST-запрос видит изменение.
- **Между `app` и read-моделью** — eventual consistency: журнал, счётчики и
  live-обновления догоняют состояние позже.
- **Доставка at-least-once**: событие может прийти повторно, а события из
  разных транзакций — не по порядку. Обработчик идемпотентен, а события
  сообщений применяются только если `Revision` больше уже известной.
- **Ошибки асинхронной обработки** клиенту не возвращаются. Если realtime
  отстал или пропустил событие, клиент перечитывает данные через REST
  ([ADR-011](adr/backend/011-realtime-rest-resync.md)).

## События и их получатели

| Событие | Когда возникает | Worker | Realtime |
|---|---|---|---|
| `ServerCreated` | Создан сервер | проекции | — |
| `ChannelCreated` | Создан канал | проекции | да |
| `InviteCreated` | Создано приглашение | проекции | — |
| `MemberJoined` | Пользователь вступил | проекции | да |
| `MemberLeft` | Пользователь вышел | проекции | да |
| `MessageCreated` | Отправлено сообщение | проекции | да |
| `MessageEdited` | Изменено сообщение | проекции | да |
| `MessageDeleted` | Удалено сообщение | проекции | да |

Тексты сообщений в журнал не попадают. Полный список полей событий —
[messaging/api.md](messaging/api.md).

Worker получает имена и данные канала по контрактам `shubcord.Contracts`.

| Событие | Опциональные поля для проекций |
|---|---|
| Все восемь | `actorDisplayName` |
| `ServerCreated` | `defaultChannelId`, `channelName` |
| `MemberJoined` | `serverName`, `userDisplayName` |
| `MemberLeft` | `userDisplayName` |
| `MessageCreated`, `MessageEdited`, `MessageDeleted` | `authorDisplayName`, `channelName` |

## Правила для кода

- Домен поднимает событие через `Entity.Raise` и не знает про БД, outbox и
  RabbitMQ. Публикацией занимается инфраструктура.
- Application сохраняет состояние и события в outbox в одной транзакции, затем
  очищает список доменных событий у агрегата.
- Событие создаётся только при реальном изменении. Если операция ничего не
  изменила, события нет.
- В команде меняется только свой агрегат. Остальное состояние по событию
  обновляет получатель.
- События не используются для синхронного чтения: клиент читает через REST,
  а события нужны для асинхронных проекций и доставки.
- Транспортный конверт (`eventId`, `eventVersion`, `occurredAt`, `actorId`)
  добавляется при публикации. По `eventId` получатель защищается от повторов.
