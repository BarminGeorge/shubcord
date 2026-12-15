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

Как устроены write-модель, производные read-модели и события — [models.md](../models.md).

## Эндпоинты

Версионированные REST-пути `app` используют префикс `/api/v1`. Gateway маршрутизирует `/api` в `app` и сохраняет полный путь, например `/api/v1/me`.

Переходные маршруты чата под `/api/servers` тоже принимают Bearer access token.
В режиме `Development` без настроенного IdP они поддерживают локальный вход
SPA через `X-User-Id`.

| Метод | Путь | Кто | Что |
|---|---|---|---|
| GET | `/api/v1/me` | вошедший | Мой профиль |
| GET | `/api/v1/servers` | вошедший | Мои серверы |
| POST | `/api/v1/servers` | вошедший | Создать сервер |
| GET | `/api/v1/servers/{id}` | участник | Сервер |
| GET | `/api/v1/servers/{id}/members` | участник | Участники |
| DELETE | `/api/v1/servers/{id}/members/me` | участник | Выйти |
| GET | `/api/v1/servers/{id}/journal` | участник | Журнал |
| POST | `/api/v1/servers/{id}/channels` | владелец | Создать канал |
| GET | `/api/v1/servers/{id}/channels` | участник | Каналы |
| POST | `/api/v1/servers/{id}/invites` | владелец | Создать приглашение |
| GET | `/api/v1/servers/{id}/invites` | владелец | Приглашения без кодов |
| POST | `/api/v1/invites/join` | вошедший | Вступить по коду |
| GET | `/api/v1/servers/{id}/channels/{cid}/messages` | участник | История |
| POST | `/api/v1/servers/{id}/channels/{cid}/messages` | участник | Отправить |
| PATCH | `/api/v1/servers/{id}/channels/{cid}/messages/{mid}` | автор | Изменить |
| DELETE | `/api/v1/servers/{id}/channels/{cid}/messages/{mid}` | автор | Удалить |

Для `POST .../messages` обязателен заголовок `Idempotency-Key` с UUID v4.
Повтор с тем же ключом и телом возвращает сохранённый ответ. Тот же ключ
с другим телом, а также параллельный запрос до завершения первого возвращают
`message.idempotency_conflict`. Ключ действует 24 часа в пределах одного пользователя (issuer и subject).
Чужой запрос с тем же UUID не получает сохранённый ответ.

Обязательные строки не могут состоять из пробелов. Максимальная длина имени
сервера и канала — 100, текста сообщения — 4000, кода приглашения — 255
(в единицах UTF-16). Ревизия при изменении и удалении начинается с 1.
Ошибки проверки дают 400 `validation_error`, неожиданные сбои — 500
`internal_error` без текста исключения.

Для `GET .../messages` поддержана курсорная пагинация ([ADR-014](../adr/backend/014-pagination.md)):
параметры `cursor` (Base64Url токен) и `limit` (по умолчанию 50, максимум 100).
Ответ возвращает `{ items: [...], nextCursor: "...", hasMore: true }`.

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
| `message.idempotency_conflict` | 409 | Тот же `Idempotency-Key`, другой текст или запрос ещё выполняется |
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
- Вызовы нужны при выдаче ticket, загрузке списка серверов для онлайна, подписках, изменении
  членства и первой проверке канала для сигнала «печатает», а не на каждое сообщение.

Ответ нужен сразу, поэтому вызов синхронный по HTTP. При недоступности app
выдача ticket возвращает `503`, методы хаба — `service_unavailable`;
затронутые подписки приостанавливаются до перепроверки.

| Метод и путь | Запрос / ответ |
|---|---|
| `POST /internal/v1/users/resolve` | `{iss, sub}` из проверенного JWT → `{userId}` |
| `GET /internal/v1/ready` | `204` после проверки внутреннего ключа и чтения из базы |
| `GET /internal/v1/users/{userId}/servers` | `{serverIds: [...]}` — полный текущий набор серверов членства для онлайна |
| `GET /internal/v1/servers/{serverId}/members/{userId}` | `{isMember, isOwner}`; отсутствие членства или сервера → `isMember:false, isOwner:false` |
| `GET /internal/v1/servers/{serverId}/channels/{channelId}` | `{channelId, serverId}`; `404 resource.not_found`, если канал не найден или принадлежит другому серверу |

Пустой `serverIds` — успешный ответ для существующего пользователя без членств;
ошибка или таймаут не заменяется пустым списком. Отсутствующий пользователь —
`404 resource.not_found`. При разрешении `iss + sub` применяется существующее
соответствие пользователя app; realtime не принимает userId от браузера.

Ошибки внутреннего API — `ProblemDetails` с полем `code`. Доменная ошибка
получает тот же HTTP-статус, что в [таблице ошибок](#ошибки). Некорректное тело
запроса даёт `validation_error`. Сбой обработки даёт `500 internal_error`.

Загрузку членств, подписки и отзыв realtime выполняет по очереди для каждого
пользователя: старый ответ не должен затереть обработанный выход.
Проверка канала не заменяет проверку членства и активной подписки.
Порядок операций — в [устройстве realtime](../realtime/implementation.md#проверка-и-отзыв-доступа).

Защита: `X-Internal-Api-Key` — общий секрет для внутренних вызовов. `app` читает его из `InternalApi__Key` (в deploy переменная уже есть у `app` и `realtime`); снаружи API не публикуется. `realtime` ходит в `app` по `InternalApi__AppUrl` (`http://app`) — переменная тоже уже есть в deploy.

Отсутствующий или неверный ключ — `401 unauthenticated`.
Таймаут запроса realtime — 2 секунды; повторы и приостановка описаны в
[API realtime](../realtime/api.md#доступ-и-приостановка).
