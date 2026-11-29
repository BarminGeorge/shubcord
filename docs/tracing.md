# Трассировки

Выбор стека: [ADR-014](adr/infra/014-tracing.md). Метрики: [monitoring.md](monitoring.md), логи: [logging.md](logging.md).

## Как устроено

```mermaid
flowchart TB
  user([браузер]) -->|HTTP| app

  subgraph env[ns shubcord-stage / shubcord-prod]
    app[app] -->|SQL| pg[(postgres)]
    app -->|"outbox → RabbitMQ<br/>traceparent в заголовке сообщения"| mq[[RabbitMQ]]
    mq --> worker[worker]
    mq --> realtime[realtime]
    worker -->|SQL| pg
    realtime -->|"HTTP, traceparent в заголовке"| app
    np[NetworkPolicy traces-to-monitoring:<br/>app, worker, realtime → :10428]
  end

  subgraph mon[ns monitoring, tier: cluster]
    vt[(VictoriaTraces :10428)]
    grafana[Grafana] -->|Jaeger API /select/jaeger| vt
  end

  app -. OTLP HTTP .-> vt
  worker -. OTLP HTTP .-> vt
  realtime -. OTLP HTTP .-> vt
  you([ты]) -->|make grafana| grafana
```

- **OpenTelemetry SDK** в каждом сервисе записывает спаны, передаёт `traceparent` дальше по цепочке и отправляет спаны пачками по OTLP.
- **VictoriaTraces** принимает OTLP на `/insert/opentelemetry`, хранит на PVC 7 дней и отдаёт трассы по Jaeger API.
- **Grafana** читает их через встроенный datasource `jaeger` (`VictoriaTraces`), отдельный UI не нужен.

## Что задаёт чарт `app`

Сервисы с `tracing: true` в `deploy/charts/app/values.yaml` (app, worker, realtime) получают стандартные переменные SDK:

| Переменная | Значение |
|---|---|
| `OTEL_SERVICE_NAME` | имя сервиса: `app`, `worker`, `realtime` |
| `OTEL_RESOURCE_ATTRIBUTES` | `deployment.environment.name=<namespace>` |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | `http://victoria-traces.monitoring:10428/insert/opentelemetry`, путь `/v1/traces` SDK дописывает сам |
| `OTEL_EXPORTER_OTLP_PROTOCOL` | `http/protobuf`: VictoriaTraces принимает OTLP только по HTTP |
| `OTEL_TRACES_SAMPLER` | `parentbased_traceidratio` |
| `OTEL_TRACES_SAMPLER_ARG` | `tracing.sampleRatio`, по умолчанию `1.0` |

Сэмплирование: первый сервис в цепочке решает, сохранять ли трассу, с вероятностью `sampleRatio`. Остальные следуют его решению из `traceparent`, поэтому трасса либо сохраняется целиком, либо не сохраняется вовсе. При нехватке места снижаем `tracing.sampleRatio` в `values/<env>.yaml`.

## Что нужно в коде сервисов (бэкенд)

Адреса и сэмплер в коде не задаём, SDK берёт их из переменных выше. Сервисы на .NET 8.

| Канал | Как |
|---|---|
| Входящий HTTP | `AddAspNetCoreInstrumentation()`, без `/health`, `/ready`, `/metrics` (фильтр), иначе пробы забьют хранилище |
| Исходящий HTTP (realtime → app) | `AddHttpClientInstrumentation()` |
| RabbitMQ | `AddSource("MassTransit")`: MassTransit сам пишет и читает `traceparent` в заголовках сообщения |
| PostgreSQL | `AddSource("Npgsql")` |
| SignalR | На .NET 8 своих спанов нет: спан отправки клиенту создаём вручную через `ActivitySource` |
| Экспорт | `AddOtlpExporter()` только для трассировок. Метрики остаются на Prometheus-экспортере `:9464`, логи в stdout |

Важно: `AddOtlpExporter()` читает только общие `OTEL_EXPORTER_OTLP_*`, переменные `OTEL_EXPORTER_OTLP_TRACES_*` он игнорирует. Поэтому чарт задаёт общие, и OTLP-экспорт метрик или логов в коде включать нельзя: они ушли бы на тот же адрес.

`traceId` в логах Serilog тот же, что в трассе: по ID из Grafana находятся логи в VictoriaLogs (`make logs`, запрос `traceId:<id>`).

## Запуск и проверка

VictoriaTraces ставится вместе с кластером (`make up` или `make cluster`), отдельной команды нет.

```bash
make grafana        # localhost:3000 → Explore → источник VictoriaTraces → Search, сервис app
make traces         # localhost:10428/select/vmui, сырые спаны без Grafana
make traces-check   # 10 тестовых трасс из stage без бэкенда (ENV=prod для prod)
```

`make traces-check` запускает генератор трасс в поде с меткой `worker`: NetworkPolicy пропускает к VictoriaTraces только app, worker и realtime. После него в Grafana появится сервис `traces-check`. Под без метки получит таймаут, так и должно быть.

App и Worker экспортируют спаны OpenTelemetry через OTLP. Для проверки
отправьте сообщение, затем найдите трассу запроса к App в
VictoriaTraces. Она содержит доставку события через RabbitMQ, обработку в
Worker и SQL-запись проекции. В Docker Compose UI трасс доступен на
`http://localhost:10428/select/vmui`.
