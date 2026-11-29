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
| `ServerCreated` | да | — |
| `ChannelCreated` | да | да |
| `InviteCreated` | да | — |
| `MemberJoined` | да | да |
| `MemberLeft` | да | да |
| `MessageCreated` | да | да |
| `MessageEdited` | да | да |
| `MessageDeleted` | да | да |

| Очередь | Что читает |
|---|---|
| `shubcord-worker` | все события |
| `shubcord-realtime` | события, отмеченные для realtime в таблице выше |

У stage и prod свои RabbitMQ, поэтому префикс окружения в именах очередей не нужен.

Очереди durable (переживают рестарт брокера), сообщения persistent (сохраняются на диск). `worker` можно масштабировать, `realtime` — нет.

## Имена exchange

App и Worker берут имена exchange из `MessagingTopology` в проекте
`shubcord.Contracts`. При выкате Job `migrate-worker` объявляет очередь
`shubcord-worker` и привязки ко всем восьми событиям до обновления сервисов.
App при старте также объявляет очереди Worker и Realtime с их привязками.
RabbitMQ сохраняет опубликованные события, пока потребители запускаются.

| Событие | Exchange |
|---|---|
| `ServerCreated` | `shubcord.events.server-created` |
| `ChannelCreated` | `shubcord.events.channel-created` |
| `InviteCreated` | `shubcord.events.invite-created` |
| `MemberJoined` | `shubcord.events.member-joined` |
| `MemberLeft` | `shubcord.events.member-left` |
| `MessageCreated` | `shubcord.events.message-created` |
| `MessageEdited` | `shubcord.events.message-edited` |
| `MessageDeleted` | `shubcord.events.message-deleted` |

Все exchange — fanout и durable.

## Outbox

Используем EF-outbox MassTransit. Событие пишется в outbox в одной транзакции с бизнес-данными. Публикует его штатный outbox delivery service MassTransit, а не наш код. Физически outbox — таблицы `OutboxMessage`, `OutboxState` и `InboxState` в БД `app`; `InboxState` создаётся моделью MassTransit, но publisher её не использует.

```mermaid
sequenceDiagram
    participant A as app
    participant D as PostgreSQL
    participant P as MassTransit outbox delivery
    participant M as RabbitMQ
    A->>D: данные + outbox
    A->>D: commit
    P->>D: взять OutboxMessage
    P->>M: publish
    M-->>P: ok
    P->>D: отметить Delivered
```

Если процесс упал после commit'а, outbox отправит событие после рестарта. Поэтому событие не теряется, но может прийти дважды.

### Несколько реплик `app`

В prod `app` работает в 2 репликах, значит и delivery service'ов два. Свою реализацию publisher'а мы не пишем: MassTransit сам разводит реплики.

- Каждая реплика запускает штатный delivery service. Он блокирует `OutboxState` (`LockId`, `RowVersion`) и забирает `OutboxMessage`, поэтому одна и та же строка не публикуется двумя репликами одновременно.
- После публикации MassTransit отмечает `OutboxState.Delivered` и `LastSequenceNumber`. Если процесс упал между publish и отметкой, сообщение опубликуется повторно. Это осознанный at-least-once, а не потеря: получатели идемпотентны по `eventId` и `revision`.
- Лидер-выборы не нужны: блокировку и распределение работы обеспечивает MassTransit.
- Порядок внутри одного outbox MassTransit сохраняет, но между разными транзакциями он не гарантируется; зависимости сообщений решаются через `revision`, остальные события идемпотентны по `eventId`.
- Если реплика умерла, блокировка снимается вместе с транзакцией, и зависшие сообщения сможет продолжить delivery service другой реплики.

### Почему delivery service в `app`, а не в `worker`

- Это фоновая часть `app` (hosted service MassTransit), а не отдельный сервис или под. Отдельного деплоя нет.
- `worker` и `realtime` — потребители. Если публикацию перенести в `worker`, падение или затор `worker` остановит публикацию событий для `realtime`.
- Outbox — таблицы в БД `app`. Читать их должен только `app`; иначе `worker` получит доступ к чужой схеме и лишние права.
- `app` и `worker` масштабируются по разной нагрузке: delivery service — по размеру outbox, worker — по обработке счётчиков.
- Если outbox всё же выносить, то в отдельный `outbox-relay`, а не в `worker`.

## События

Транспортные типы находятся в проекте `shubcord.Contracts`. Пространство
имён `app.Application.Contracts.Events` сохраняет прежние идентификаторы
MassTransit. У всех событий есть `eventId`, `eventVersion`, `occurredAt`,
`actorId` и опциональное поле `actorDisplayName`.

| Событие | Поля |
|---|---|
| `ServerCreated` | `serverId`, `name`, `createdAt`, опциональные `defaultChannelId`, `channelName` |
| `ChannelCreated` | `channelId`, `serverId`, `name`, `createdAt` |
| `InviteCreated` | `inviteId`, `serverId`, `code`, `createdAt`, `expiresAt` |
| `MemberJoined` | `serverId`, `inviteCode`, `joinedAt`, опциональные `serverName`, `userDisplayName` |
| `MemberLeft` | `serverId`, опциональное `userDisplayName` |
| `MessageCreated` | `messageId`, `serverId`, `channelId`, `authorId`, `body`, `createdAt`, `editedAt`, `deletedAt`, `revision`, опциональные `authorDisplayName`, `channelName` |
| `MessageEdited` | `messageId`, `serverId`, `channelId`, `body`, `createdAt`, `editedAt`, `revision`, опциональные `authorDisplayName`, `channelName` |
| `MessageDeleted` | `messageId`, `serverId`, `channelId`, `createdAt`, `editedAt`, `deletedAt`, `revision`, опциональные `authorDisplayName`, `channelName` |

`inviteCode` равен `null`, если членство создано без приглашения: так появляется
владелец при создании сервера. Для входа по приглашению передаётся код, который
использовал пользователь.

`revision` растёт при изменении и удалении сообщения. В событиях членства
`actorId` идентифицирует участника, в событиях создания канала и приглашения —
создателя. В `MessageEdited` и `MessageDeleted` `actorId` идентифицирует
автора, а при удалении Worker сохраняет `body = null`. Отсутствие новых
опциональных полей допустимо в ранее опубликованных событиях версии 1.
Формат уведомлений для браузера описан в [API realtime](../realtime/api.md).

## Получатели

| Сервис | Правило |
|---|---|
| `worker` | Проверяет `revision`. Повтор не меняет счётчик дважды |
| `realtime` | Сообщает об изменениях сообщений и каналов; при изменении членства проверяет app и обновляет доступ |

## Обработка событий в realtime

Обработчик ждёт завершения отправки через SignalR. После успешной обработки
MassTransit подтверждает событие брокеру. Это не подтверждение получения каждым
браузером; отсутствие подключённых получателей тоже считается успехом.

```mermaid
flowchart TD
    E[Событие из очереди] --> H[Обработать и дождаться отправки]
    H -->|Успех| A[Подтвердить брокеру]
    H -->|Временная ошибка| R[Повторить обработку]
    R --> H
    R -->|Попытки исчерпаны| D[Очередь ошибок]
```

| Ситуация | Действие |
|---|---|
| Временное исключение | Три повтора через 200 мс, 1 и 3 секунды |
| Неверные поля или неподдерживаемый eventVersion | Без повторов в `shubcord-realtime_error` |
| Нет обработчика для типа события | `shubcord-realtime_skipped`, метрика и разбор причины |
| Попытки исчерпаны | `shubcord-realtime_error` и диагностика |

После исправления оператор повторно публикует событие с прежним eventId.
Отдельное постоянное хранилище обработанных событий в realtime не нужно.
После частичной отправки повтор заново выбирает текущих активных получателей;
часть вкладок может получить дубль. Это безопасно: уведомление вызывает чтение
REST. Нельзя считать событие обработанным до завершения действий.
Уже выбранную отправку последующий отзыв доступа не отменяет.

### Если app недоступен при проверке членства

Realtime приостанавливает затронутые подписки (`Paused`), исключает их
из рассылки и сигналов «печатает», сохраняет фоновую проверку в памяти.
Только после обоих действий обработчик может успешно завершиться и подтвердить
событие. Ошибка регистрации проверки остаётся ошибкой обработки.
Так долгий сбой app не занимает все обработчики очереди ожиданием ответа.

Проверки продолжаются отдельно от повторов RabbitMQ: таймаут 2 секунды,
паузы 1, 2, 5, 10, затем 30 секунд с небольшим случайным разбросом.
При подтверждённом членстве восстанавливаются только ещё желаемые подписки
живых соединений; им отправляется `ServerResyncRequired`. При подтверждённом
выходе доступ отзывается всем вкладкам. Неверный внутренний ключ не означает выход.
Проверки нужны до актуального ответа или исчезновения заинтересованных соединений.
Детали — [проверка доступа в realtime](../realtime/implementation.md#проверка-и-отзыв-доступа).

Рестарт теряет проверки вместе с соединениями; новые подключения проверяют права
заново. Отказ фоновой проверки делает сервис неготовым и требует восстановления.
Если событие членства попало в очередь ошибок, отзыв ещё не завершён:
нужны исправление и повторная публикация. Фиксированного срока отзыва нет.

### Если RabbitMQ недоступен

Транспорт восстанавливает связь с брокером; до этого realtime не готов.
Открытые WebSocket не закрываются автоматически. Клиенты получают
`ServiceStateChanged {isAvailable:false}`, после восстановления —
`{isAvailable:true}` и перечитывают данные и онлайн.

Служебное уведомление может потеряться. Активная вкладка продолжает сверку
каждые 30 секунд и при возврате на передний план; `GetPresence` при неготовности
возвращает `service_unavailable`. Восстанавливается показанное состояние,
а не вся история промежуточных изменений.

`PresenceChanged`, `TypingStarted`, `ServerMembershipChanged`,
`ServerAccessRevoked`, `ServerResyncRequired` и `ServiceStateChanged` создаёт
realtime. Это не новые сохраняемые бизнес-события в RabbitMQ.
