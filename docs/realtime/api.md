# realtime — API

`realtime` держит соединения и присылает события. Бизнес-данных у него нет — только память.

SignalR — библиотека ASP.NET Core для realtime-связи. WebSocket — постоянное двустороннее соединение, поверх которого обычно работает SignalR. RabbitMQ — брокер сообщений.

```mermaid
flowchart LR
    web[SPA] -->|/hub| rt[realtime]
    rt -->|внутренний API| app[app]
    mq[(RabbitMQ)] -->|события| rt
```

## Ticket

Ticket — одноразовая непрозрачная строка. Она заменяет JWT (подписанный токен пользователя) в URL, чтобы токен не попадал в логи.

```mermaid
sequenceDiagram
    participant W as SPA
    participant R as realtime
    participant A as app
    W->>R: POST /hub/ticket + JWT
    R->>A: resolve iss + sub
    A-->>R: userId
    R-->>W: ticket на 60 секунд
```

- Ticket одноразовый.
- Живёт 60 секунд.
- В логи не пишется.
- Если `app` недоступен — `503`.

Внутренний контракт `app` — в [app/api.md](../app/api.md). Адрес `app` берётся из `InternalApi__AppUrl` (`http://app`), ключ — из `InternalApi__Key`; обе переменные уже есть в deploy.

Ответ:

```json
{ "ticket": "4Vf8...", "expiresAt": "2026-10-25T12:08:00Z", "expiresIn": 60 }
```

## Подключение

```mermaid
sequenceDiagram
    participant W as SPA
    participant R as realtime
    W->>R: WebSocket /hub?access_token=ticket
    R->>R: достать и удалить ticket
    R-->>W: соединение открыто
```


## Методы

| Метод | Что делает | Ошибки |
|---|---|---|
| `SubscribeServer(serverId)` | Подписать на сервер | `server.membership_required` |
| `UnsubscribeServer(serverId)` | Отписать | — |
| `StartTyping(serverId, channelId)` | «Печатает» | `server.membership_required`, `subscription.required` |

`SubscribeServer` возвращает:

```json
{ "serverId": "...", "onlineUserIds": ["..."] }
```

Подписка — сервер, события которого получает это соединение.

`StartTyping`: не чаще раза в 3 секунды, живёт 5 секунд, отправителю не возвращается.

## События

| Событие | Что внутри |
|---|---|
| `MessageCreated` | Полное сообщение |
| `MessageEdited` | Новая `revision` |
| `MessageDeleted` | `body: null` |
| `MemberJoined` | `serverId`, `userId`, `joinedAt` |
| `MemberLeft` | `serverId`, `userId` |
| `ChannelCreated` | `channelId`, `serverId`, `name` |
| `TypingStarted` | `serverId`, `channelId`, `userId`, `expiresAt` |
| `PresenceChanged` | `serverId`, `userId`, `isOnline` |

События могут повторяться и приходить не по порядку. Клиент применяет сообщение, только если `revision` больше известной. `revision` — номер версии сообщения.

## Presence

Presence — кто сейчас онлайн.

```mermaid
stateDiagram-v2
    [*] --> Offline
    Offline --> Online: есть соединение и подписка
    Online --> Offline: соединение закрыто
```

- Онлайн = есть соединение.
- Онлайн в сервере = есть соединение и подписка на сервер.
- Первая подписка — `PresenceChanged true`.
- Последняя отписка или уход — `false`.
- Всё в памяти.

## Проверка членства

```mermaid
flowchart TD
    E[Событие]
    E --> A[Спросить app]
    A --> M{Участник?}
    M -->|да| S[Отправить]
    M -->|нет| D[Удалить подписку]
```

## Ошибки

| Код | Когда |
|---|---|
| `server.membership_required` | Не участник или сервера нет |
| `subscription.required` | Нет подписки |
| `service_unavailable` | `app` недоступен |
| `validation_error` | Пустой ID |

HTTP-ошибки: `401` на плохой ticket, `503` при выдаче ticket.