# Брокер сообщений

RabbitMQ — брокер сообщений. MassTransit — .NET-библиотека для публикации и получения сообщений через брокер. Exchange — точка публикации; queue — очередь получателя. Через брокер общаются `app`, `worker` и `realtime`.

```mermaid
flowchart LR
    app[app] --> outbox[(Outbox)]
    outbox --> ex{{Событие}}
    ex --> wq[[worker queue]]
    ex --> rq[[realtime queue]]
    wq --> worker[worker]
    rq --> realtime[realtime]
```

- Событие уходит только после commit'а (фиксации транзакции в БД).
- Доставка at-least-once: сообщение доставят минимум один раз, поэтому дубликаты бывают.
- Порядок не гарантируется.
- Каждый получатель умеет обрабатывать повторно: идемпотентность — повтор не меняет результат.

## Кто что получает

| Событие | worker | realtime |
|---|---|---|
| `MessageCreated` | да | да |
| `MessageEdited` | да | да |
| `MessageDeleted` | да | да |
| `MemberJoined` | нет | да |
| `MemberLeft` | нет | да |
| `ChannelCreated` | нет | да |

| Очередь | Что читает |
|---|---|
| `shubcord-worker` | события сообщений |
| `shubcord-realtime` | все события |

У stage и prod свои RabbitMQ, поэтому префикс окружения в именах очередей не нужен.

Очереди durable (переживают рестарт брокера), сообщения persistent (сохраняются на диск). `worker` можно масштабировать, `realtime` — нет.

## Outbox

Outbox — таблица в БД `app`: событие пишется в одной транзакции с бизнес-данными.

```mermaid
sequenceDiagram
    participant A as app
    participant D as PostgreSQL
    participant P as Outbox publisher
    participant M as RabbitMQ
    A->>D: данные + журнал + outbox
    A->>D: commit
    P->>D: взять outbox
    P->>M: publish
    M-->>P: ok
    P->>D: отметить опубликованным
```

Если процесс упал после commit'а, outbox отправит событие после рестарта. Поэтому событие не теряется, но может прийти дважды.

### Несколько publisher'ов (2 реплики `app`)

В prod `app` работает в 2 репликах, значит и publisher'ов два. Они не мешают друг другу:

- Каждый publisher забирает свою пачку строк outbox через `SELECT ... FOR UPDATE SKIP LOCKED` и lease-поля `locked_by` / `locked_until`. Строку, которую уже взял один publisher, другой не получит — пачки не пересекаются. А если publisher упадет не опубликовав событие то аренда истечет и событие не потеряется
- После успешной публикации publisher ставит `published_at`. Если процесс упал между publish и отметкой, строку позже возьмёт другой publisher и опубликует повторно. Это осознанный at-least-once, а не потеря: получатели идемпотентны по `eventId`.
- Лидер-выборы не нужны: publisher'ы не соревнуются за один поток, а делят строки между собой. Добавление реплики увеличивает throughput разбора outbox.
- Порядок событий не гарантируется и между репликами; зависимости между событиями решаются через `revision` и перечитывание состояния, а не через порядок доставки.
- Lease (`locked_until`) возвращает зависшие строки в работу, если реплика умерла, не успев их опубликовать.

### Почему publisher в `app`, а не в `worker`

- `publisher` — не отдельный сервис и не отдельный под, а фоновая часть `app`: hosted service внутри процесса приложения. Отдельного деплоя нет.
- `worker` и `realtime` — потребители. Если publisher перенести в `worker`, падение или затор `worker` остановит публикацию событий для `realtime`.
- Outbox — таблица в БД `app`. Читать её должен только `app`; иначе `worker` получит доступ к чужой схеме и лишние права.
- `app` и `worker` масштабируются по разной нагрузке: publisher — по размеру outbox, worker — по обработке счётчиков.
- Если publisher всё же выносить, то в отдельный `outbox-relay`, а не в `worker`.

## События

У всех есть `eventId`, `eventVersion`, `occurredAt`, `actorId`.

| Событие | Поля |
|---|---|
| `MessageCreated` | `messageId`, `serverId`, `channelId`, `authorId`, `clientMessageId`, `body`, `createdAt`, `editedAt`, `deletedAt`, `revision` |
| `MessageEdited` | то же, с новым текстом и `revision` |
| `MessageDeleted` | то же, `body: null`, `deletedAt`, новая `revision` |
| `MemberJoined` | `serverId`, `userId`, `joinedAt` |
| `MemberLeft` | `serverId`, `userId` |
| `ChannelCreated` | `channelId`, `serverId`, `name`, `createdBy`, `createdAt` |

`revision` — номер версии сообщения; растёт при изменении и удалении.

## Получатели

| Сервис | Правило |
|---|---|
| `worker` | Проверяет `revision`. Повтор не меняет счётчик дважды |
| `realtime` | При членстве перечитывает `app`, а не верит событию |