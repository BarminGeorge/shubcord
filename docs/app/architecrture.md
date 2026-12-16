# Архитектура и внутренние сервисы app

## 1. Слои проекта app

| Слой | Зависимости | Ответственность |
| --- | --- | --- |
| **app.Domain** | - | Бизнес-сущности, их правила, права доступа, ошибки и доменные события. |
| **app.Application** | `app.Domain` | Пользовательские сценарии |
| **app.Infrastructure** | `app.Application`, `app.Domain` | Реализация репозиториев для PostgreSQL, маппинги таблиц, миграции, хранение событий в transactional outbox и публикация в RabbitMQ. |
| **app.WebAPI** | `app.Application`, `app.Domain` | Публичный REST API (`/api/v1`) и внутренний API (`/internal/v1`). |


## 2. Обобщенная схема запроса

### 1. Аутентификация

```mermaid
sequenceDiagram
    autonumber
    actor Client as Клиент (Web SPA)
    participant AuthMW as JwtBearerHandler
    participant UserMW as UserProfileMiddleware
    participant UserRepo as IUserProfileRepository
    participant DB as PostgreSQL
    participant Endpoint as API Controller / Endpoint

    Client->>AuthMW: Отправка HTTP-запроса с Bearer JWT
    AuthMW->>AuthMW: Локальная проверка подписи по JWKS
    alt Невалидный или истёкший токен
        AuthMW-->>Client: Ошибка авторизации (401 Unauthorized)
    else Токен валиден
        AuthMW->>UserMW: Передача данных пользователя
        UserMW->>UserRepo: Запрос профиля по внешним идентификаторам
        UserRepo->>DB: Поиск профиля по паре iss и sub
        DB-->>UserRepo: Найденный профиль или null
        alt Первый вход (профиль не найден)
            UserMW->>UserRepo: Регистрация нового профиля
            UserMW->>DB: Сохранение профиля в БД
        end
        UserMW->>UserMW: Запись внутреннего пользователя в HttpContext
        UserMW->>Endpoint: Передача запроса контроллеру
    end

```


### 2. Проверка прав доступа

```mermaid
sequenceDiagram
    autonumber
    participant API as WebAPI Контроллер
    participant App as Application
    participant DB as PostgreSQL
    participant Policy as ServerAccessPolicy
    actor Client as Клиент

    API->>App: Запуск сценария с входными данными
    App->>DB: Загрузка контекста для проверки
    DB-->>App: Данные из БД

    App->>Policy: Проверка прав доступа
    alt Нет прав или ресурс не найден
        Policy-->>App: Доступ запрещён
        App-->>API: Ошибка доступа
        API-->>Client: HTTP-ошибка (403 Forbidden / 404 Not Found)
    else Доступ разрешён
        Policy-->>App: Доступ подтверждён
        Note over App: Переход к чтению или записи
    end

```


### 3.1 Если запрос на чтение

```mermaid
sequenceDiagram
    autonumber
    participant App as Application
    participant DB as PostgreSQL
    participant API as WebAPI Контроллер
    actor Client as Клиент

    Note over App: Права подтверждены
    App->>DB: Запрос данных
    DB-->>App: Выборка данных (DTO)
    App-->>API: Передача результата
    API-->>Client: Успешный ответ с данными (200 OK)

```

### 3.2 Если запрос на изменение

```mermaid
sequenceDiagram
    autonumber
    participant App as Application
    participant Entity as Доменная сущность
    participant DB as PostgreSQL
    participant API as WebAPI Контроллер
    actor Client as Клиент

    Note over App: Права подтверждены
    App->>Entity: Выполнение действия с сущностью
    alt Нарушено бизнес-правило
        Entity-->>App: Ошибка доменного правила
        App-->>API: Ошибка операции
        API-->>Client: HTTP-ошибка (409 Conflict / 422 Unprocessable)
    else Бизнес-правило соблюдено
        Entity->>Entity: Обновление полей и регистрация доменного события
        Entity-->>App: Успешное изменение
        App->>DB: Атомарное сохранение сущности и события в Outbox
        DB-->>App: Фиксация транзакции подтверждена
        App-->>API: Передача результата выполнения
        API-->>Client: Успешный ответ (200 OK / 201 Created)
    end

```


### 4. Запрос по внутреннему API

```mermaid
sequenceDiagram
    autonumber
    participant Caller as Внешний сервис (realtime)
    participant Filter as InternalApiKeyFilter
    participant Ctrl as InternalApiController
    participant App as Application
    participant DB as PostgreSQL

    Caller->>Filter: Внутренний HTTP-запрос с секретным ключом
    Filter->>Filter: Проверка валидности API-ключа
    alt Ключ не совпадает или отсутствует
        Filter-->>Caller: Ошибка доступа (401 Unauthorized / 403 Forbidden)
    else Ключ валиден
        Filter->>Ctrl: Передача запроса контроллеру
        Ctrl->>App: Запуск сценария
        App->>DB: Поиск в таблице
        DB-->>App: Данные из БД
        App-->>Ctrl: Подготовка результата
        Ctrl-->>Caller: Успешный ответ с данными (200 OK)
    end

```

## 3. Интерфейсы и сервисы

| Сервис | Слой объявления | Описание | Набор методов контракта | Через что реализуется |
| :--- | :--- | :--- | :--- | :--- |
| `ServerAccessPolicy` | `Domain` | Проверка прав доступа пользователей | <ul><li>`CanAccessServer(...)`</li><li>`CanManageServer(...)`</li><li>`CanWriteMessages(...)`</li><li>`CanEditMessage(...)`</li><li>`CanDeleteMessage(...)`</li></ul> | C#-класс без внешних зависимостей (проверяет правила на основе переданных моделей сущностей) |
| `IUserProfileRepository` | `Domain` | Доступ к данным профилей пользователей, привязанных к внешнему IdP | <ul><li>`GetByIdentityAsync(issuer, subject, ct)`</li><li>`GetByIdAsync(userId, ct)`</li><li>`Add(profile)`</li></ul> | `UserProfileRepository` в `Infrastructure` через `AppDbContext` (PostgreSQL) |
| `IServerRepository` | `Domain` | Управление серверами | <ul><li>`GetByIdAsync(serverId, ct)`</li><li>`Add(server)`</li><li>`Update(server)`</li></ul> | `ServerRepository` в `Infrastructure` через `AppDbContext` (PostgreSQL) |
| `IServerMemberRepository` | `Domain` | Управление членством пользователей на сервере и их ролями | <ul><li>`GetAsync(serverId, userId, ct)`</li><li>`IsMemberAsync(serverId, userId, ct)`</li><li>`Add(member)`</li><li>`Remove(member)`</li></ul> | `ServerMemberRepository` в `Infrastructure` через `AppDbContext` (PostgreSQL) |
| `IMessageRepository` | `Domain` | Чтение и сохранение сообщений | <ul><li>`GetByIdAsync(messageId, ct)`</li><li>`Add(message)`</li><li>`Update(message)`</li></ul> | `MessageRepository` в `Infrastructure` через `AppDbContext` (PostgreSQL) |
| `IUnitOfWork` | `Application` | Транзакция для Outbox в БД | `SaveChangesAsync(ct)` | `AppDbContext` в `Infrastructure` |
| `ICurrentUser` | `Application` | Предоставление идентификатора и контекста текущего пользователя прикладным сценариям | <ul><li>`UserId { get; }`</li><li>`Issuer { get; }`</li><li>`Subject { get; }`</li><li>`IsAuthenticated { get; }`</li></ul> | `HttpCurrentUser` в `WebAPI` через доступ к `IHttpContextAccessor` |
| `IInternalUserService` | `Application` | Выполнение служебных сценариев для внутренних вызовов от realtime | <ul><li>`ResolveUserAsync(issuer, subject, ct)`</li><li>`GetMemberStatusAsync(serverId, userId, ct)`</li></ul> | `InternalUserService` в `Infrasrtructure` (запросы через `AppDbContext`) |
| `IClock` | `Application` | Абстракция системного времени | `UtcNow { get; }` | Класс `SystemClock` (`DateTimeOffset.UtcNow`) в слое `Infrastructure` |

## 4. Обработка ошибок
Обработка ошибок происходит на 3-х уровнях:

1. **Валидация запросов:**
* **Что делает:** Проверяет корректность типов, форматов, обязательных полей и граничных значений DTO. В случае ошибки возвращает **400 Bad Request** клиенту, не вызывая бизнес-логику.
* **Реализация:** FluentValidation (adr-009)


2. **Ожидаемые бизнес-ошибки через паттерн `Result`:**
* **Что делает:** Результат операции передается в объекте `Result`. В случае возникновении ошибки сохраняет информацию о ней в этом объекте, не выбрасывая исключение. `Result` маппится в HTTP ответ.
* **Реализация:** FluentResult (adr-010)


3. **Глобальный перехват исключение:**
* **Что делает:** Перехватывает все необработанные исключения и возвращает клиенту **500 Internal Server Error**
* **Реализация:** IExceptionHandler

## 5. Publisher

Фоновый процесс, который берет события из Outbox таблицы и кладет в очередь. Используем реализацию из MassTransit.