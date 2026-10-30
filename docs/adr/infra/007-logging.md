# ADR-007: Сбор логов: Vector + VictoriaLogs

## Контекст

Сервисы пишут Serilog JSON в stdout (`traceId`, `correlationId`), требования называют ELK. Ограничения: minikube на 6 ГБ и поиск по `traceId` через все сервисы.

Замер на minikube, один и тот же Vector:

| | VictoriaLogs | Loki + Grafana |
|---|---|---|
| Память | 162 Mi, 1 под | ~325 Mi, 2 пода |
| Поиск по `traceId` | `traceId:<id>`, 15 мс | `{namespace=...} \| json \| traceId=...`, 30 мс |
| UI | встроенный | Grafana |

## Альтернативы

| Вариант | Почему нет |
|---|---|
| ELK / OpenSearch | Elasticsearch просит от 1-2 ГБ heap, не помещается в minikube |
| Loki + Grafana | Вдвое тяжелее, `traceId` нельзя сделать меткой, поиск перебором |
| Fluent Bit | Равноценен, у Vector конфиг проще читать |
| OTel Collector | Выигрыш только при одном агенте на логи и трейсы, а трейсы сервисы шлют по OTLP напрямую в хранилище |
| victoria-logs-collector (vlagent) | Нечем подставить `level: Information`: Serilog не пишет `@l` для Information, у Vector это VRL |

## Решение

Vector (DaemonSet) читает `/var/log/pods`, разбирает JSON и отправляет в VictoriaLogs single (PVC) по API Elasticsearch. Namespace `logging`, официальные Helm-чарты.

## Почему

- Вдвое легче Loki и в разы легче ELK.
- Индекс по всем полям: поиск по `traceId` без настройки.
- Приём по API Elasticsearch: формат логов как для ELK.

## Последствия

- Отход от ELK из требований курса согласован тимлидом с курсом, `requirements.md` обновлён.
- Не собираем namespace `logging` (петля из логов самого хранилища) и `kube-system` (шум calico, на старте Vector раздувался до OOM).
- `traceId` должен быть полем JSON, а не частью текста сообщения.
