# Логи

Vector собирает stdout подов и отправляет в VictoriaLogs (ADR-007). Ставится helmfile из `deploy/scripts/cluster.sh`, общий на кластер, namespace `logging`.

```mermaid
flowchart LR
  subgraph env[ns shubcord-stage / shubcord-prod]
    pods[поды app, worker, realtime<br/>Serilog JSON в stdout]
  end

  pods --> files[(/var/log/pods на ноде)]

  subgraph logging[ns logging]
    vector[DaemonSet vector] -->|Elasticsearch bulk API| vl[StatefulSet victoria-logs] --> pvc[(PVC 1Gi)]
  end

  files --> vector
```

| Что | Где |
|---|---|
| сборщик, разбор Serilog | `deploy/cluster/vector-values.yaml` |
| хранение 7 дней, до 80% диска | `deploy/cluster/victoria-logs-values.yaml` |
| версии чартов | `deploy/helmfile.yaml.gotmpl` |

Не собираются `logging` (иначе петля из логов самого хранилища) и `kube-system` (шум).

## Контракт для сервисов

Serilog пишет в stdout JSON через `RenderedCompactJsonFormatter`, по строке на событие: у обычного `CompactJsonFormatter` нет готового текста `@m`. Vector превращает `@m` в `message`, `@l` в `level` (Serilog не пишет `@l` для Information, тогда `level: Information`), остальные поля поднимает как есть.

`traceId` и `correlationId` пишем отдельными полями JSON, не внутри текста сообщения: иначе по ним не найти.

## Поиск

```bash
make logs              # localhost:9428/select/vmui, держит терминал
```

| Что найти | LogsQL |
|---|---|
| все логи одного запроса | `traceId:0af7651916cd43dd8448eb211c80319c` |
| ошибки по сервисам за час | `_time:1h level:Error \| stats by (kubernetes.container_name) count()` |
| логи сервиса за 5 минут | `_time:5m kubernetes.container_name:worker` |
| окружение | `kubernetes.pod_namespace:shubcord-stage` |

UI по умолчанию ищет за последние 5 минут, диапазон меняется кнопкой с часами сверху. Первые логи после установки появляются примерно через минуту.

## Документация

- [LogsQL](https://docs.victoriametrics.com/victorialogs/logsql/), [UI и HTTP API](https://docs.victoriametrics.com/victorialogs/querying/)
- [Vector -> VictoriaLogs](https://docs.victoriametrics.com/victorialogs/data-ingestion/vector/)
- [источник kubernetes_logs](https://vector.dev/docs/reference/configuration/sources/kubernetes_logs/), [VRL](https://vector.dev/docs/reference/vrl/)
