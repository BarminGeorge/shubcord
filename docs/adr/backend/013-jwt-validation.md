# ADR-013: Проверка JWT в сервисах — Microsoft.AspNetCore.Authentication.JwtBearer

## Контекст

ADR-003 выбрал внешний OIDC IdP и локальную валидацию JWT по JWKS, ADR-007 — ZITADEL с JWT access token. Сервисы (`app`, будущий `realtime` и любые следующие) должны проверять подпись и claims сами, без похода в IdP на каждом запросе, и сохранять единый стандарт аутентификации.

Нужно закрыть вопрос библиотеки: своего кода для разбора JWT, скачивания discovery/JWKS, кэша ключей и их ротации писать не хотим. Ограничения: `net8.0`, ASP.NET Core, ZITADEL как произвольный OIDC-провайдер, интеграция с `[Authorize]` и SignalR (ADR-006). В коде сейчас аутентификация не подключена — в чарте есть только конфигурация `Auth__Authority`, `Auth__Audience`, `Auth__MetadataAddress`, `Auth__RequireHttpsMetadata`.

## Альтернативы

| Вариант | Почему не выбран |
|---|---|
| `System.IdentityModel.Tokens.Jwt` + `Microsoft.IdentityModel.Protocols.OpenIdConnect` вручную | Это те же примитивы, что внутри `JwtBearer`, но discovery, кэш JWKS, обновление по неизвестному `kid`, проверку `iss`/`aud`/`exp` и сборку `ClaimsPrincipal` пришлось бы писать самим. Ровно тот код, которого мы хотим избежать. |
| `OpenIddict.Validation.AspNetCore` | Зрелая валидация с JWKS, но это часть стека OpenIddict: лишние концепции, регистрация и настройка ради проверки токенов ZITADEL. Для MVP избыточно. |
| `Microsoft.Identity.Web` | Готовый слой, но заточен под Microsoft Entra ID; для произвольного OIDC добавляет вендорные абстракции и конфигурацию. |
| `Auth0.AspNetCore.Authentication` / SDK другого вендора | Привязка к чужому вендору, хотя IdP у нас ZITADEL. |
| Ручной разбор JWKS и RSA | Свой криптокод: кэш, ротация, выбор ключа по `kid`, `alg`; высокий риск ошибки. |
| Проверка только на Gateway | ADR-003: внутренние вызовы могут идти мимо gateway, сервис не должен доверять сети. |

## Решение

Используем **`Microsoft.AspNetCore.Authentication.JwtBearer`** — официальный пакет ASP.NET Core (MIT), линия **8.0.x** под `net8.0`.

- Пакет подключается явным `PackageReference` в `app.WebAPI` (и в будущий проект `realtime`): в shared framework его нет. Точный патч фиксируется в `csproj`, плавающих диапазонов нет.
- В `app` схема по умолчанию — `JwtBearer`. В `realtime` маршруты явно выбирают схему в политиках авторизации. Опции `JwtBearer` читаются из секции `Auth`:
  - `Authority` ← `Auth__Authority` (публичный issuer, `iss` сверяется с ним);
  - `Audience` ← `Auth__Audience` (для ZITADEL — id проекта, он же в `aud`);
  - `MetadataAddress` ← `Auth__MetadataAddress` (если задан — discovery берётся оттуда);
  - `RequireHttpsMetadata = false` только для локального HTTP; в prod — TLS;
  - `MapInboundClaims = false`, чтобы claims оставались как в токене (`sub`, `preferred_username`).
- `TokenValidationParameters`: `ValidateIssuer`, `ValidateAudience`, `ValidateIssuerSigningKey`, `ValidateLifetime` включены; `ClockSkew = 2 минуты` (как в [auth/api.md](../../auth/api.md)).
- **Разделение access token и ID token:** ZITADEL подписывает оба токена одним ключом и при запросе scope проекта помещает `projectId` в `aud` обоих токенов. Для защиты от подстановки ID token в защищённые API-эндпоинты сервис проверяет наличие claim `jti` (JWT ID), который ZITADEL выпускает исключительно для access token (в обработчике `JwtBearerEvents.OnTokenValidated`: если `jti` отсутствует или пуст, вызывается `context.Fail(...)`, что приводит к `401 Unauthorized`).
- JWKS не кэшируем сами: встроенный `ConfigurationManager` скачивает `.well-known/openid-configuration`, затем `jwks_uri`, держит ключи в кэше, обновляет их в фоне (по умолчанию раз в 12 часов) и перезапрашивает при неизвестном `kid` (не чаще интервала обновления, по умолчанию 5 минут). Значения по умолчанию используем, тюним только при реальной необходимости.
- Защита — `[Authorize]`/`RequireAuthorization`; невалидный токен → `401`. Выпуск, refresh и отзыв токенов остаются на IdP; introspection не используем.
- `POST /hub/ticket` использует `JwtBearer` и отклоняет истёкший `exp` даже внутри `ClockSkew`. Для `/hub` отдельный обработчик атомарно погашает одноразовый ticket, восстанавливает внутренний `userId` и передаёт SignalR срок исходного JWT. [ADR-006](006-realtime-ticket-auth.md)

## Почему

- **Официальный и минимальный.** Пакет первого лица, развивается вместе с ASP.NET Core, лицензия MIT; подключение — несколько строк конфигурации, без своего криптокода.
- **Всё нужное уже внутри.** Discovery, кэш JWKS, ротация по `kid`, проверка `iss`/`aud`/`exp`/`nbf`, сборка `ClaimsPrincipal` — из коробки, что совпадает с ADR-003.
- **Единый стандарт.** `app`, `realtime` и будущие сервисы настраиваются одинаково (`Auth__*`), интегрируются с `[Authorize]`, DI, логированием и SignalR.
- **Без вендорной привязки.** Работает с любым OIDC-провайдером; ZITADEL можно заменить без переписывания валидации.
- **Без лишнего стека.** В отличие от OpenIddict/`Microsoft.Identity.Web` не добавляет серверных или вендорных абстракций.

## Последствия

- **Новая зависимость** `Microsoft.AspNetCore.Authentication.JwtBearer` 8.0.x в `app.WebAPI` и будущем `realtime`; обновляем вместе с target framework, не попутно с фичами (правило в `backend/AGENTS.md`).
- **Изменения только в коде сервисов.** Конфигурация в чарте и настройки ZITADEL уже готовы; `deploy` и IdP менять не нужно.
- **Закрыт открытый вопрос ADR-003/ADR-007 о TTL кэша JWKS:** действуют интервалы библиотеки (фон 12 ч, не чаще 5 мин при неизвестном `kid`). Если ротация ключей потребует быстрее — меняем `AutomaticRefreshInterval`/`RefreshInterval`, а не пишем свой кэш.
- **Отзыв access token не мгновенный:** он живёт до `exp`; для MVP это принято. Logout в SPA и сессия ZITADEL — отдельные механизмы.
- **Clock skew 2 минуты** отличаются от дефолтных 5: узлы должны быть синхронизированы по времени, иначе `401` на границе `exp`/`nbf`.
- **Claims остаются сырыми;** модель ролей/RBAC — отдельный ADR.
- **Тесты:** интеграционные через `WebApplicationFactory` с тестовым issuer/JWKS по ADR-005; тестовых проектов пока нет. Обязательный сценарий: проверка, что валидный access token проходит, а ID token (без `jti`) или невалидный токен возвращают `401`.

## Открытые вопросы

- Формат claims и модель ролей/прав (RBAC) — пересекается с ADR-003.
- Обновление токена в долгих SignalR-соединениях — ADR-003/ADR-006.
