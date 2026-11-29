# auth — API

`auth` — готовый провайдер входа. Своего API мы не пишем.

IdP — **ZITADEL**, разворачивается Helm-чартом. Настройки ниже привязаны к его OIDC discovery. Устройство ZITADEL, консоль и эксплуатация — [zitadel.md](zitadel.md).

## Термины

| Термин | Что это |
|---|---|
| OAuth 2.0 | Протокол, по которому приложение получает ограниченный доступ к данным пользователя, не узнавая его пароль. Вместо пароля приложение получает токен — временный ключ доступа. |
| OIDC | OpenID Connect — слой поверх OAuth 2.0, который добавляет вход в приложение. Он позволяет проверить, кто пользователь, и получить его базовый профиль. |
| IdP | Identity Provider — сервер, который хранит учётные записи и выполняет вход. Он проверяет учётные данные, ведёт сессию и выдаёт токены. В нашей схеме это `auth`. |
| JWT | JSON Web Token — компактный текстовый токен, внутри которого записаны данные о пользователе и его правах. IdP подписывает токен, поэтому сервис может проверить, что его не изменили. Содержимое не зашифровано: любой, у кого есть токен, может его прочитать. |
| Claims | Утверждения внутри JWT — пары «поле: значение». Они отвечают на вопросы: кто выдал токен, кому он предназначен, когда истекает и кого представляет. |
| `kid` | Key ID — идентификатор ключа, которым подписан JWT. Он записан внутри токена и помогает сервису быстро найти нужный публичный ключ среди нескольких. |
| JWKS | JSON Web Key Set — набор публичных ключей IdP в формате JSON. По этим ключам сервис проверяет подпись JWT, не обращаясь к IdP на каждом запросе. |
| Signature | Цифровая подпись — криптографический результат, который IdP создаёт приватным ключом на основе содержимого токена. Сервис проверяет подпись публичным ключом и так убеждается, что токен выдал IdP и его не подделали. |
| PKCE | Proof Key for Code Exchange — механизм защиты входа для приложений, которые не могут надёжно хранить секрет, например браузера. Клиент создаёт одноразовый секрет и отправляет его хэш при входе, а сам секрет предъявляет при обмене кода на токены. |
| Access token | Токен доступа — короткоживущий JWT, который приложение передаёт в API. По нему сервис понимает, кто делает запрос и что этому пользователю разрешено. |
| Refresh token | Токен обновления — долгоживущий токен, который позволяет получить новый access token без повторного ввода пароля. Хранится только на клиенте и не передаётся в URL. |
| ID token | Токен идентификации — JWT с данными о пользователе для клиента: имя, логин и уникальный ID. Нужен, чтобы приложение могло показать профиль; для доступа к API используется access token. |
| Bearer | Способ передачи токена в HTTP-заголовке `Authorization`. Слово Bearer означает «предъявитель»: кто предъявил токен, тот и считается его владельцем, поэтому токен нельзя передавать по незащищённым каналам. |
| SPA | Single Page Application — веб-приложение, которое загружает один HTML-каркас и дальше переключает экраны без полной перезагрузки страницы. Экранов может быть много; «одностраничное» относится к способу загрузки, а не к количеству экранов. |
| Discovery | Документ с настройками OIDC-провайдера. По нему клиент узнаёт адреса экрана входа, обмена кода на токены и публичных ключей, чтобы не хранить их вручную. |

## Вход

Вход идёт по Authorization Code Flow + PKCE: IdP выдаёт одноразовый код, клиент меняет его на токены, PKCE защищает обмен.

```mermaid
sequenceDiagram
    participant W as SPA
    participant A as auth
    participant P as app
    W->>A: /authorize + PKCE
    A-->>W: code
    W->>A: /token + code_verifier
    A-->>W: access, refresh, id
    W->>P: Bearer access
    P->>A: JWKS (редко)
    P-->>W: данные
```

| Стрелка | Что происходит | Зачем |
|---|---|---|
| `SPA → auth: /authorize + PKCE` | SPA отправляет запрос на вход и передаёт параметры, включая PKCE-хэш. | Получить одноразовый код, не передавая пароль и токены через браузер. |
| `auth → SPA: code` | IdP после входа возвращает одноразовый код. | Код можно безопасно передать через redirect; сам по себе он бесполезен. |
| `SPA → auth: /token + code_verifier` | SPA меняет код на токены и предъявляет исходный PKCE-секрет. | Доказать, что токены запрашивает тот же клиент, который начал вход. |
| `auth → SPA: access, refresh, id` | IdP выдаёт три токена. | `access` — для API, `refresh` — для продления, `id` — для профиля. |
| `SPA → app: Bearer access` | SPA вызывает API, передавая access token в заголовке. | `app` понимает, кто пользователь и что ему разрешено. |
| `app → auth: JWKS (редко)` | `app` забирает discovery-документ и публичные ключи IdP, кэширует их. | Проверять подпись JWT локально, не ходя в IdP на каждый запрос. Обычно бывает при старте и смене ключей. |
| `app → SPA: данные` | `app` возвращает ответ API. | Пользователь получает запрошенные данные. |

Сплошная стрелка — запрос, пунктирная — ответ. `app` не отправляет access token в `auth` на проверку: он проверяет подпись сам по JWKS.

1. SPA показывает свой экран входа и по кнопке открывает `authorization_endpoint` IdP.
2. Передаёт параметры:

| Параметр | Что значит |
|---|---|
| `client_id` | ID приложения в IdP |
| `redirect_uri` | Куда вернуть код; должен совпадать с настройкой IdP |
| `response_type=code` | Просим одноразовый код, а не токен |
| `scope=openid profile email offline_access` | `openid` включает OIDC, `profile` даёт имя, `email` — почту, `offline_access` — refresh token |
| `scope=urn:zitadel:iam:org:project:id:{projectId}:aud` | ZITADEL: положить ID проекта в `aud` |
| `scope=urn:zitadel:iam:org:idp:id:{githubIdpId}` | ZITADEL: сразу перенаправить в GitHub, не показывая hosted login |
| `state` | Случайная строка; клиент проверяет её после возврата — защита от подделки ответа |
| `nonce` | Случайная строка; попадает в ID token — защита от повторной подстановки |
| `code_challenge` | S256-хэш от `code_verifier` для PKCE |
| `code_challenge_method=S256` | Алгоритм хэша для PKCE |

3. IdP возвращает `code` — одноразовый код.
4. SPA меняет код на токены через `token_endpoint`, передавая `code_verifier`.
5. IdP проверяет, что S256(`code_verifier`) совпадает с `code_challenge`, и выдаёт access, refresh и ID token.
6. SPA шлёт access token в `app`; `app` проверяет подпись и claims.

В `shubcord-web` включена настройка ZITADEL `idTokenUserinfoAssertion`, чтобы
получать отображаемое имя из профиля в ID-токене.

`state` и `nonce` — одноразовые значения: `state` защищает от подделки ответа, `nonce` — от повторной подстановки ID token.

### Discovery

Адреса берутся из discovery-документа — JSON с эндпоинтами IdP:

```http
GET {Auth__Authority}/.well-known/openid-configuration
```

| Поле | Что это |
|---|---|
| `issuer` | Публичный URL IdP; должен совпасть с `iss` в JWT |
| `authorization_endpoint` | Точка входа IdP; с reserved scope сразу ведёт к внешнему провайдеру |
| `token_endpoint` | Обмен кода на токены |
| `jwks_uri` | Адрес JWKS |

### Конфигурация JwtBearer

Секция `Auth` привязывается к `JwtBearerOptions`:

| Переменная | Свойство | Значение |
|---|---|---|
| `Auth__Authority` | `Authority` | публичный issuer |
| `Auth__Audience` | `Audience` | `shubcord` — плейсхолдер; для ZITADEL финальное значение — ID проекта |
| `Auth__MetadataAddress` | `MetadataAddress` | `<Auth__Authority>/.well-known/openid-configuration` |
| `Auth__RequireHttpsMetadata` | `RequireHttpsMetadata` | `false` — discovery по HTTP внутри кластера |

`MetadataAddress` — это discovery, а не сам JWKS: `jwks_uri` берётся из документа. `Authority` остаётся публичным issuer'ом, `iss` в токене должен ему соответствовать.

`*.localhost` из пода резолвится в loopback, поэтому `cluster.sh` добавляет в CoreDNS rewrite `auth.<домен>` → `traefik.traefik.svc.cluster.local`; сервис `traefik` слушает 8000. MetadataAddress остаётся публичным (`<Auth__Authority>/.well-known/openid-configuration`), запрос идёт через Gateway с Host `auth.<домен>:8000`, и ZITADEL выбирает нужный инстанс. `jwks_uri` в discovery тоже публичный, поэтому скачивается по тому же rewrite. `RequireHttpsMetadata=false` — внутри кластера HTTP. Между окружениями различаются только значения ExternalDomain, Auth__Authority и Auth__Audience.

#### ZITADEL в Helm

- Официальный чарт даёт сервисы `idp-zitadel` (API, порт 8080) и `idp-zitadel-login`; наружу их публикуют HTTPRoute через общий Gateway.
- `ExternalDomain`, `ExternalPort`, `ExternalSecure` задают публичный `Auth__Authority` и `issuer` в discovery.
- `Auth__Audience` для ZITADEL — ID проекта; SPA запрашивает scope `urn:zitadel:iam:org:project:id:{projectId}:aud`, чтобы он попал в `aud`.
- Scope `urn:zitadel:iam:org:idp:id:{githubIdpId}` пропускает экран выбора провайдера и сразу ведёт в GitHub. `projectId` и `githubIdpId` SPA читает из `/config.js`; если `githubIdpId` пуст, scope не добавляется и показывается hosted login.

## Claims

| Claim | Что значит | Пример | Проверка |
|---|---|---|---|
| `iss` | Issuer — кто выдал токен | `https://auth.example.com` | Совпадает с `issuer` из discovery (= `Auth__Authority`) |
| `sub` | Subject — стабильный ID пользователя в IdP | `8f14e45f...` | Не наш ID |
| `aud` | Audience — для кого токен | `shubcord` | Совпадает с `Auth__Audience`; в ZITADEL это массив, проверяем вхождение |
| `exp` | Expiration — когда истекает, Unix time | `1760000000` | Сейчас меньше `exp` |
| `nbf` | Not Before — когда начинает действовать | `1760000000` | Сейчас больше или равно `nbf` |
| `iat` | Issued At — когда выдан | `1760000000` | Справочно |
| `name` | Отображаемое имя | `Иван` | Для профиля |
| `preferred_username` | Логин | `ivan` | Для профиля |

Имя: `name` → `preferred_username` → `Пользователь`.

`sub` — не наш ID. `UserProfile.Id` создаёт `app`.

JWT не шифрует payload: любой, у кого есть токен, читает claims. Секретов внутри быть не должно.

## Проверка JWT

```mermaid
flowchart LR
    J[JWT] --> S{Подпись по JWKS}
    S --> I{iss и aud}
    I --> E{exp и nbf}
    E -->|ок| OK[Пропустить]
    E -->|нет| F[401]
```

1. Взять `kid` и `alg` из header.
2. Найти ключ `kid` в кэше JWKS.
3. Если ключа нет — один раз обновить JWKS: возможно, IdP сменил ключи.
4. Проверить подпись.
5. Проверить `iss`, `aud`, `exp`, `nbf`. Расхождение часов — до 2 минут (clock skew).
6. Собрать `ClaimsPrincipal`; дальше код работает с `sub` и именем.

JWKS кэшируется. Запрос к IdP — только при входе и смене ключей, не на каждом запросе. `app` и `realtime` проверяют одинаково.

Почему не только на Gateway: gateway маршрутизирует, но внутренние вызовы могут идти мимо него. Сервис не должен доверять сети. Подробнее — [ADR-003](../adr/backend/003-auth.md).

## Realtime

JWT не идёт в URL SignalR: URL попадает в логи, историю и `Referer`. Вместо него — ticket.

Подробнее — [realtime/api.md](../realtime/api.md).
