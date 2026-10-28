# app — API

`app` — главный сервис: серверы, каналы, приглашения, сообщения, журнал.

```mermaid
flowchart LR
    web[SPA] -->|/api/v1| app[app]
    app --> db[(PostgreSQL)]
    app --> outbox[(Outbox)]
    outbox --> mq[(RabbitMQ)]
    realtime[realtime] -->|внутренний API| app
```

JWT — подписанный токен; `Bearer` — схема передачи его в заголовке `Authorization`. IdP — сервер входа, который выдаёт токены. Outbox — таблица в БД, куда событие пишется вместе с бизнес-данными. RabbitMQ — брокер сообщений.

## Эндпоинты

Все публичные REST-пути `app` — с префиксом `/api/v1`. Gateway маршрутизирует `/api` в `app` и **не обрезает** префикс, поэтому сервис принимает полный путь (`/api/v1/me`), а не `/me`.

| Метод | Путь | Кто | Что |
|---|---|---|---|
| GET | `/api/v1/me` | вошедший | Мой профиль |
| GET | `/api/v1/servers` | вошедший | Мои серверы |
| POST | `/api/v1/servers` | вошедший | Создать сервер |
| GET | `/api/v1/servers/{id}` | участник | Сервер |
| GET | `/api/v1/servers/{id}/members` | участник | Участники |
| DELETE | `/api/v1/servers/{id}/members/me` | участник | Выйти |
| GET | `/api/v1/servers/{id}/audit` | участник | Журнал |
| POST | `/api/v1/servers/{id}/channels` | владелец | Создать канал |
| GET | `/api/v1/servers/{id}/channels` | участник | Каналы |
| POST | `/api/v1/servers/{id}/invites` | владелец | Создать приглашение |
| GET | `/api/v1/servers/{id}/invites` | владелец | Приглашения без кодов |
| POST | `/api/v1/invites/join` | вошедший | Вступить по коду |
| GET | `/api/v1/servers/{id}/channels/{cid}/messages` | участник | История |
| POST | `/api/v1/servers/{id}/channels/{cid}/messages` | участник | Отправить |
| PATCH | `/api/v1/servers/{id}/channels/{cid}/messages/{mid}` | автор | Изменить |
| DELETE | `/api/v1/servers/{id}/channels/{cid}/messages/{mid}` | автор | Удалить |

## Ошибки

```json
{ "status": 409, "code": "message.version_conflict", "detail": "Сообщение уже изменили" }
```

| Код | HTTP | Когда |
|---|---|---|
| `validation_error` | 400 | Плохой формат |
| `unauthenticated` | 401 | Нет или истёк JWT |
| `server.owner_required` | 403 | Нужен владелец |
| `message.not_author` | 403 | Нужен автор |
| `resource.not_found` | 404 | Нет ресурса |
| `server.membership_required` | 404 | Не участник |
| `message.deleted` | 409 | Сообщение удалено |
| `message.version_conflict` | 409 | Не та `expectedRevision` |
| `message.idempotency_conflict` | 409 | Тот же ID, другой текст |
| `invite.expired` | 409 | Приглашение истекло |
| `invite.exhausted` | 409 | Кончились использования |
| `member.owner_cannot_leave` | 409 | Владелец не выходит |
| `invite.expiration_invalid` | 422 | Неверный `expiresAt` |
| `invite.max_uses_invalid` | 422 | `maxUses < 1` |

## Внутренний API

Внутренний API — HTTP-контракт только для других сервисов, не для браузера. Он живёт под `/internal/v1` — это отдельный префикс, не `/api/v1`; через Gateway не публикуется.

Зачем он нужен:

- `realtime` не хранит бизнес-данных — только соединения и подписки в памяти. Узнать «кто это» и «можно ли ему» ему негде, кроме `app`.
- `userId` по данным входа: в JWT лежит `sub` — ID у провайдера входа, а не наш. Соответствие знает только `app`.
- Членство: событие в очереди говорит «что-то изменилось», а не «участник ли он прямо сейчас». События опаздывают, повторяются и приходят не по порядку, поэтому `realtime` перечитывает членство в `app`, а не верит событию.
- Вызовов мало: при выдаче ticket и при изменении членства, а не на каждое сообщение.

Ответ нужен сразу, поэтому вызов синхронный по HTTP: без него нельзя ни выдать ticket, ни открыть поток событий. Если `app` недоступен, `realtime` вернёт `503`.

```mermaid
sequenceDiagram
    participant R as realtime
    participant A as app
    R->>A: POST /internal/v1/users/resolve
    A-->>R: userId
    R->>A: GET /internal/v1/servers/{id}/members/{userId}
    A-->>R: isMember, isOwner
```

Защита: `X-Internal-Api-Key` — общий секрет для внутренних вызовов. `app` читает его из `InternalApi__Key` (в deploy переменная уже есть у `app` и `realtime`); снаружи API не публикуется. `realtime` ходит в `app` по `InternalApi__AppUrl` (`http://app`) — переменная тоже уже есть в deploy.
