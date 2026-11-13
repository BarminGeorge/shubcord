# ADR-009: Сбор метрик: VictoriaMetrics single + Grafana

## Контекст

Требования: метрики Prometheus (`/metrics`), что собирать, описано в [metrics.md](../../metrics.md). Нужен дашборд с SLO. minikube на 6 ГБ, логи уже в VictoriaLogs (ADR-007).

Замер на minikube, цели одинаковые:

| | Память | Подов |
|---|---|---|
| VictoriaMetrics single | 195 Mi | 1 |
| Prometheus | 247 Mi | 1 |
| victoria-metrics-k8s-stack | 255 Mi | 3 + CRD |

## Альтернативы

| Вариант | Почему нет |
|---|---|
| Prometheus | Тяжелее на четверть, не из экосистемы VictoriaLogs |
| k8s-stack, оператор и CRD | Три пода вместо одного |
| Общая труба курса | Нужны интернет и креды, сборщик всё равно наш |
| Vector как сборщик | Не находит поды в Kubernetes, только статический список |
| `grafana/grafana` | Чарт deprecated, заменён `grafana-community/grafana` |

Экспортеры:

| Источник | Выбор | Почему не другое |
|---|---|---|
| HTTP app и IdP | Встроенные метрики Traefik | Метрики самих сервисов: упавший сервис не сообщит о своих ошибках |
| HTTP realtime | Код сервиса | Traefik: через него идёт только WebSocket `/hub`, сессия считается одним долгим запросом и ломает p95 |
| RabbitMQ | Встроенный плагин `rabbitmq_prometheus` | Отдельный `rabbitmq_exporter`: лишний под, а плагин официальный и уже включён в образе |
| PostgreSQL: соединения, диск | `postgres_exporter` в поде базы | Отдельным подом: нужен доступ к базе в NetworkPolicy. OTel Collector: целый коллектор ради одной базы |
| PostgreSQL: ожидание соединения, ошибки | Код сервисов (Npgsql) | `postgres_exporter`: очередь за соединением живёт в пуле сервиса, ошибку видит сервис, а не база |
| Outbox, worker, realtime | Код сервисов (MassTransit, OpenTelemetry) | sql_exporter для outbox: SQL по схеме бэкенда в репозитории инфры сломается при смене схемы |
| Поды | `kube-state-metrics` и cAdvisor | metrics-server: только текущие CPU и память для `kubectl top`, без рестартов и истории |
| Узел | Не снимаем | В `metrics.md` метрик узла нет |

## Решение

Namespace `monitoring`, метка `tier: cluster`: ставится вместе с кластером в `make up` и работает всегда, иначе нет истории.

- `victoria-metrics-single`: сама собирает цели по аннотациям `prometheus.io/*` на Service и хранит.
- `kube-state-metrics`: рестарты и реплики.
- `grafana`: дашборды из JSON в репозитории.

Сервисы отдают `/metrics` на порту 9464, доступ к нему только из `monitoring`.

## Последствия

- Замену Prometheus согласовать с курсом, как в ADR-007.
- Метрики app, worker и realtime появятся, когда бэкенд откроет порт 9464.
- Алерты не входят, кандидат на vmalert.
