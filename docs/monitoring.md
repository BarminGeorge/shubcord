# Мониторинг

Сбор метрик: [ADR-012](adr/infra/012-metrics.md). Что и зачем собираем: [metrics.md](metrics.md). Деплой в целом: [deploy.md](deploy.md).

## Как устроено

```mermaid
flowchart LR
  you([ты]) -->|make grafana| grafana

  subgraph mon[ns monitoring, tier: cluster]
    grafana[Grafana] -->|PromQL| vm[(VictoriaMetrics)]
    ksm[kube-state-metrics]
  end

  vm -->|аннотация на поде| traefik
  vm -->|аннотация на Service| ksm
  vm -->|аннотация на Service| rabbit
  vm -->|задание rabbitmq-queues| rabbit
  vm -->|аннотация на Service| pgexp

  subgraph traefikns[ns traefik]
    traefik[Traefik :9100]
  end

  subgraph env[ns shubcord-stage / shubcord-prod]
    rabbit[RabbitMQ :15692<br/>встроенный плагин]
    subgraph pgpod[под postgres / idp-postgres]
      pg[postgres]
      pgexp[postgres_exporter :9187]
    end
    np[NetworkPolicy from-monitoring:<br/>порт metrics только из ns monitoring]
  end
```

VictoriaMetrics сама ищет цели через Kubernetes API раз в 30 секунд. Цель включается аннотацией `prometheus.io/scrape: "true"`, порт берётся из `prometheus.io/port`:

- задание `kubernetes-service-endpoints` смотрит аннотации на Service: RabbitMQ, `postgres_exporter`, `kube-state-metrics`;
- задание `kubernetes-pods` смотрит аннотации на поде: Traefik, чарт ставит их сам.

Новый экспортер подключается аннотациями, values VictoriaMetrics править не нужно. Правки самих заданий VictoriaMetrics перечитывает без рестарта (`promscrape.configCheckInterval`).

У `kubernetes-service-endpoints` включён `honor_labels`: `kube-state-metrics` отдаёт метрики про поды всех namespace, и метка `namespace` должна остаться от пода, а не от самого `kube-state-metrics`. Иначе stage и prod сложатся в одну линию.

## Кто что отдаёт

| Источник | Как | NetworkPolicy |
|---|---|---|
| Traefik | Сам, порт 9100. HTTP RED для app и idp. Корзины времени ответа заданы в `traefik-values.yaml`, среди них есть 0.5 с под SLO | нет ограничений в ns `traefik` |
| RabbitMQ | Встроенный плагин `rabbitmq_prometheus`, порт 15692. `/metrics` отдаёт только суммы по брокеру, поэтому очереди собирает отдельное задание `rabbitmq-queues` с `/metrics/detailed`. Аварийная отметка памяти считается от лимита контейнера (`rabbitmq.memoryLimitMi`), а не от памяти узла | `from-monitoring` |
| PostgreSQL (`postgres`, `idp-postgres`) | Sidecar `postgres_exporter` в том же поде, порт 9187, подключается по `127.0.0.1` | `from-monitoring` |
| Поды | `kube-state-metrics` (рестарты, реплики, размер PVC) и cAdvisor в kubelet (CPU, память) | не нужна: идёт через Kubernetes API, не напрямую |
| app, worker, realtime | Пока не отдают: ждём код бэкенда на порту 9464 (`from-monitoring` уже пропускает) | `from-monitoring` |

## Запуск и проверка

Мониторинг ставится вместе с кластером, отдельной команды нет:

```bash
make up        # кластер и мониторинг вместе с остальным tier: cluster
make grafana   # localhost:3000, пароль admin из Secret grafana в ns monitoring
make metrics   # localhost:8428/vmui, сырые метрики без Grafana
```

В vmui запрос `up`: значение 1 по каждой цели значит, что VictoriaMetrics до неё дотянулась.

## Дашборд

Папка Grafana `shubcord`, дашборд "shubcord: метрики". JSON лежит в `deploy/cluster/grafana-dashboards/shubcord.json`
и генерируется `gen_dashboard.py` рядом, руками его не редактируем (см. README там же). В релиз Grafana его
подкладывает `deploy/cluster/grafana-dashboards.yaml.gotmpl`.

| Ряд | Что видно |
|---|---|
| SLO и SLA за 30 дней | Доля запросов без 5xx и доля быстрее 500 мс по app и IdP. Зелёный: SLO соблюдается, оранжевый: нарушен SLO, красный: нарушен SLA |
| HTTP | Запросы в секунду, доля 5xx за 5 минут с линиями SLO и SLA, p95 с линией SLO |
| RabbitMQ | Длина очередей, DLQ, получатели, память от аварийной отметки, сработавшие отметки |
| PostgreSQL | Занятые соединения, размер баз от размера тома |
| Поды | CPU от запроса, память от лимита, рестарты, доступные реплики Deployment и StatefulSet |

Пороги и цели взяты из `metrics.md`. Все линии разбиты по namespace.

CPU меряем относительно `request`, а не `limit`: лимита CPU у наших сервисов нет осознанно, чтобы не включать
throttling (`charts/app/templates/_helpers.tpl`, `app.containerSecurity`). Память меряем относительно `limit`,
он есть.

## Чего пока нет

- Метрик app, worker, realtime из кода: порт 9464 не открыт, пока бэкенд не допишет экспортер метрик. HTTP app уже виден через Traefik, панелей outbox, worker и realtime на дашборде пока нет, добавим вместе с кодом.
- Заполненности диска RabbitMQ в процентах: kubelet не отдаёт статистику томов hostPath, а у minikube тома такие. На дашборде есть только сработавшая отметка диска. Для PostgreSQL берём размер баз к размеру PVC.
- Алертов по порогам из `metrics.md`: кандидат на vmalert, отдельная задача, не входит в shu-26.
