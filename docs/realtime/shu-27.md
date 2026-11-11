# SHU-27. Каркас realtime

В solution `backend/shubcord/shubcord.sln` добавлен отдельный ASP.NET Core
проект `realtime.Host`, `net8.0`. Он запускается независимо от app и не имеет
ссылок на его проекты. Это эксплуатационная основа, а не готовый realtime:
целевое поведение описано в [SHU-17](shu-17.md) и [API](api.md).

## Структура

```text
backend/shubcord/
├── realtime.Host/
│   ├── Program.cs                 # сборка и запуск процесса
│   ├── Configuration/             # регистрация DI, middleware и телеметрии
│   ├── Health/                    # проверка готовности реализации
│   ├── Observability/             # traceId/correlationId для Serilog
│   ├── Transport/RealtimeHub.cs   # пустой хаб, маршрут не открыт
│   ├── Application/README.md      # место будущих сценариев
│   ├── State/README.md            # место будущего реестра в памяти
│   ├── Integrations/README.md     # место будущих HTTP/MQ интеграций
│   ├── appsettings.json
│   └── Dockerfile
├── realtime.Host.Tests/           # проверки настоящего HTTP pipeline
└── .dockerignore
```

Transport будет вызывать сценарии Application; сценарии будут использовать
State и Integrations. Состояние процесса не хранит данные сообщений и каналов:
ими владеет app. Отдельные библиотеки и интерфейсы пока не нужны.
README в трёх будущих модулях обозначают границы, кода в них ещё нет.

Зарегистрированы SignalR (keepalive 15 секунд, таймаут клиента 30 секунд)
и `IMemoryCache`. Хаб не содержит методов и не подключён через `MapHub`:
`/hub`, `/hub/negotiate` и `/hub/ticket` возвращают `404`. Маршрут появится
вместе с ticket-аутентификацией по [ADR-006](../adr/backend/006-realtime-ticket-auth.md).

## Что можно проверить сейчас

| Endpoint | Результат |
|---|---|
| `GET /health` | `200 Healthy`: процесс обслуживает HTTP, без проверок зависимостей |
| `GET /ready` | `503 Unhealthy`: сценарии и интеграции ещё не реализованы |
| `GET /metrics` | `200`: метрики HTTP, пригодные для сбора Prometheus |

`/ready` намеренно всегда неготов. Его нельзя включить настройкой, чтобы
пустой каркас не выдавал себя за работающий сервис. При реализации нужны
проверки инициализации, app и обработчика RabbitMQ вместо временной проверки
`ImplementationReadinessCheck`. Внешний сбой не должен ломать `/health`.
Пути и порт контейнера согласованы с существующим [Helm-шаблоном](../../deploy/charts/app/templates/services.yaml).
С таким каркасом Kubernetes запустит процесс, но не допустит его к трафику.
Релиз с ожиданием Ready не завершится успешно до реализации сервиса.

Логи Serilog выводятся в stdout как compact JSON. Поля `traceId` и
`correlationId` равны идентификатору текущей трассы; вне трассы они пустые.
Заголовки авторизации, тела и query string не включаются в журнал HTTP.
Стандартные информационные HTTP-логи ASP.NET Core отключены уровнем Warning.

OpenTelemetry собирает HTTP server/client spans и отправляет трассы по OTLP
в Jaeger или Collector. Query string удаляется из server spans, чтобы будущий
ticket не попадал в телеметрию. Метрики HTTP включают длительность и статус;
метрик соединений, подписок и очереди пока нет. Prometheus exporter закреплён
на `1.15.3-beta.1`: официальный exporter для ASP.NET Core пока предварительный.

## Локальный запуск

Из корня репозитория, с установленным .NET SDK 8 или новее и runtime ASP.NET Core 8:

```powershell
dotnet restore backend/shubcord/shubcord.sln
dotnet build backend/shubcord/shubcord.sln --no-restore
$env:ASPNETCORE_HTTP_PORTS = '5082'
$env:OTEL_EXPORTER_OTLP_ENDPOINT = 'http://localhost:4317'
$env:OTEL_EXPORTER_OTLP_PROTOCOL = 'grpc'
dotnet run --project backend/shubcord/realtime.Host --no-launch-profile
```

Проверки из другого терминала:

```powershell
curl.exe -i http://localhost:5082/health
curl.exe -i http://localhost:5082/ready
curl.exe http://localhost:5082/metrics
dotnet test backend/shubcord/realtime.Host.Tests --no-restore
dotnet format backend/shubcord/shubcord.sln --verify-no-changes
```

Без Jaeger HTTP и метрики работают, но экспорт трасс не подтверждён.
Readiness не зависит от доступности телеметрии. Адрес по умолчанию для OTLP —
`http://localhost:4317`; для просмотра трасс нужен настроенный приёмник.

## Тесты телеметрии

Обычные HTTP-тесты используют `RealtimeWebApplicationFactory`. Настройки
инструментации, ресурса и OTLP exporter остаются настоящими, но его HTTP-транспорт
заменён обработчиком в памяти. Тестовые трассы не отправляются по сети, даже
если адрес OTLP задан в окружении. В памяти доступны и завершённые операции,
и сериализованные данные экспорта, и события Serilog.

`OtlpTests` проверяет отсутствие сетевой отправки обычными тестами и отдельно
подтверждает настоящую доставку для HTTP/protobuf и gRPC. Получатель запускается
на случайном порту loopback, не требует Docker или внешнего Collector. Переменные
окружения восстанавливаются после теста; проверки выполняются непараллельно.
Перед выгрузкой тест ждёт завершения операции, без задержек через `sleep`.

`DiagnosticsTests` проверяет ответы 200, 404 и 503, включая исключение проверки
здоровья, которое создаётся только в тесте. Фиктивные ticket, JWT, внутренний
ключ и тело запроса должны отсутствовать в логах и экспортируемых трассах.
Параметры URL отсутствуют в server span; поля `traceId` и `correlationId`
сохраняются в журнале запроса и соответствуют его трассе.

## Docker

Контекст сборки — `backend/shubcord`, а не корень репозитория:

```powershell
docker build -f backend/shubcord/realtime.Host/Dockerfile -t shubcord-realtime:local backend/shubcord
docker run --rm --read-only --tmpfs /tmp -p 5082:80 shubcord-realtime:local
```

Двухэтапная сборка использует .NET SDK/ASP.NET 8, итоговый процесс работает
под UID/GID `10001`, слушает HTTP `0.0.0.0:80`, пишет только в stdout.
Для OTLP передайте адрес приёмника через `-e OTEL_EXPORTER_OTLP_ENDPOINT=...`;
`localhost` внутри контейнера означает сам контейнер.

## Конфигурация и дальнейшая реализация

ASP.NET Core читает `appsettings.json` и переменные окружения, последние
имеют приоритет. Секретов и обязательных заглушек ключей в настройках нет.

| Настройка | Статус |
|---|---|
| `ASPNETCORE_HTTP_PORTS` | Используется сейчас; в образе `80` |
| `Serilog__MinimumLevel__Default` | Используется сейчас; по умолчанию `Information` |
| `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_EXPORTER_OTLP_PROTOCOL` | Используются сейчас стандартным OTLP exporter |
| `OTEL_SERVICE_NAME`, `OTEL_RESOURCE_ATTRIBUTES` | Настройки ресурса OpenTelemetry; базовое имя `shubcord-realtime` |
| `Auth__Authority/Audience/MetadataAddress/RequireHttpsMetadata` | Будущая проверка JWT по JWKS |
| `InternalApi__AppUrl/Key` | Будущий клиент app |
| `RabbitMq__Host/Username/Password` | Будущая интеграция RabbitMQ |

Последние три группы уже предусмотрены в Helm, но каркас их ещё не читает.
Секреты задаются извне, в Kubernetes — через Secret.

Следующие этапы: JWT → одноразовый ticket → защищённый WebSocket; реестр
соединений и членств; подписки и отзыв доступа; онлайн и «печатает»;
обработчики RabbitMQ и фоновые проверки готовности. События нужно вынести
в общий проект контрактов, не создавать копии внутри сервисов.
MassTransit при подключении — `8.5.12` по [ADR-008](../adr/backend/008-masstransit-version.md).
Подробные алгоритмы и ограничения остаются в [деталях устройства](implementation.md).

Основа телеметрии: [Serilog ASP.NET Core](https://github.com/serilog/serilog-aspnetcore),
[OTLP exporter](https://github.com/open-telemetry/opentelemetry-dotnet/tree/main/src/OpenTelemetry.Exporter.OpenTelemetryProtocol),
[Prometheus exporter](https://github.com/open-telemetry/opentelemetry-dotnet/tree/main/src/OpenTelemetry.Exporter.Prometheus.AspNetCore).
