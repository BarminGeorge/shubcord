# ADR-006: Аутентификация SignalR — одноразовый ticket и reconnect

## Контекст

Браузер передаёт credentials WebSocket-подключения в URL. JWT в query может
попасть в access-логи и мониторинг, записывающий URL. Нужно сократить последствия
такой утечки, сохранив bearer-модель REST из [ADR-003](003-auth.md).
SPA подключается через Gateway; текущий framework — `net8.0`.
Кроме входа требуется ограничить срок уже открытого соединения.

## Альтернативы

| Вариант | Почему нет |
|---|---|
| JWT в query | Утечка даёт доступ до истечения исходного токена |
| httpOnly-cookie | Возможный вариант, но меняет принятую модель входа и требует отдельного решения по cookie, origin и CSRF; BFF сам по себе не обязателен |
| Кастомный Authorization-заголовок WebSocket | Браузерный WebSocket API не позволяет установить произвольный заголовок handshake |
| Credentials в WebSocket-подпротоколе | Потребуется собственная интеграция с транспортом; стандартной передачи ticket через `access_token` достаточно |
| Анонимное соединение и вход первым сообщением | Добавляет неаутентифицированное состояние соединения и отдельный протокол допуска |
| Обновление principal без reconnect | Для MVP на `net8.0` не вводим дополнительный механизм и не обновляем framework ради него |

## Решение

Выдачу и погашение ticket обслуживают разные схемы аутентификации:

1. `POST /hub/ticket` требует JWT в `Authorization: Bearer`; `JwtBearer`
   проверяет подпись по JWKS, issuer, audience и срок. Через внутренний API `app`
   пара `iss` + `sub` разрешается в `userId`.
2. Realtime генерирует криптографически случайный непрозрачный ticket и сохраняет
   в `IMemoryCache` claims, `userId` и срок исходного JWT (`jwtExp`). Срок допуска
   ticket — `expiresAt = min(now + 60 секунд, jwtExp)`; ответ содержит фактические
   `expiresAt` и `expiresIn`, не обязательно полные 60 секунд. Отдельное поле
   `authenticationExpiresAt = jwtExp` сообщает клиенту срок аутентификации соединения.
3. Клиент использует только WebSockets с `skipNegotiation: true` и передаёт ticket
   в `access_token`. SSE и Long Polling в MVP не поддерживаются.
4. Для `/hub` отдельный `AuthenticationHandler` читает и удаляет ticket
   **под одним общим коротким lock**. Все пути погашения используют этот lock:
   последовательность `IMemoryCache.Get` + `Remove` сама по себе не атомарна.
   Запись удаляется до возврата результата аутентификации; её сроки проверяются
   также при погашении. Неизвестный, истёкший или уже использованный ticket — `401`.
5. Handler создаёт principal из сохранённых данных и устанавливает
   `AuthenticationProperties.ExpiresUtc = jwtExp`. Для хаба включён
   `CloseOnAuthenticationExpiration`. 60-секундный срок допуска ticket не является
   сроком жизни соединения. Непрозрачную строку не передаём JWT-валидатору через
   `OnMessageReceived`.

```mermaid
sequenceDiagram
    participant B as SPA
    participant T as POST /hub/ticket
    participant K as IMemoryCache
    participant H as Ticket AuthenticationHandler
    B->>T: Bearer JWT
    T->>T: Проверить JWT и разрешить userId через app
    T->>K: Ticket, claims, jwtExp; допуск не более 60 секунд
    T-->>B: ticket, expiresAt, expiresIn, authenticationExpiresAt
    B->>H: WebSocket /hub?access_token=ticket
    critical Общий lock погашения
        H->>K: Получить, удалить и проверить срок ticket
    end
    H-->>B: Соединение с ExpiresUtc = jwtExp
    Note over B,H: При новой попытке подключения нужен новый ticket
```

Каждая попытка подключения, включая retry после неудачного handshake, получает
новый ticket: погашенный ticket не возвращается в cache. В `accessTokenFactory`
не сохраняем одну строку на все попытки.

Клиент перед истечением JWT пробует продлить вход, останавливает прежнее соединение
и подключается с новым ticket. Если клиент не успел, сервер закрывает соединение
по `jwtExp`; применяется тот же сценарий reconnect. Ошибка продления требует
повторного входа. После подключения клиент заново подписывается и восстанавливает
данные по [ADR-011](011-realtime-rest-resync.md).

JWT, ticket, внутренний API-ключ и query с credentials не записываются в логи
сервиса, Gateway и мониторинга. Ticket остаётся секретом: утёкшая до погашения
строка может быть использована первой посторонним клиентом. Одноразовость
сокращает риск, но не делает URL безопасным для логирования.

## Почему

Решение сохраняет JWT для REST, использует имеющийся `IMemoryCache` и встроенное
закрытие соединения по сроку аутентификации. Reconnect обновляет principal без
нового протокола внутри хаба. WebSockets-only исключает необходимость повторно
аутентифицировать ticket на negotiate и запросах HTTP-fallback.

## Последствия

- Для MVP остаётся одна реплика realtime. Ticket и WebSocket должны попасть
  в один процесс; масштабирование требует отдельного решения для ticket,
  соединений и рассылки, а не только смены cache.
- Рестарт теряет неиспользованные tickets и активные соединения. Клиент получает
  новый ticket; фиксированного срока восстановления при сбое не обещаем.
- Недоступность `app` при выдаче ticket — `503`. Истёкший JWT нельзя продлить
  выдачей ticket; сначала требуется обновить вход.
- Сети без WebSocket не поддерживаются MVP. Проверяем именно этот транспорт.
- Обновление auth создаёт короткий разрыв событий; данные восстанавливаются
  через REST, а не повторным использованием старого ticket.
- Контракт — [realtime API](../../realtime/api.md); сценарии —
  [SHU-17](../../realtime/shu-17.md). Поведение срока аутентификации описано в
  [документации SignalR](https://learn.microsoft.com/en-us/aspnet/core/signalr/authn-and-authz?view=aspnetcore-8.0).
