# Мониторинг

Сбор метрик: [ADR-009](adr/infra/009-metrics.md). Что и зачем собираем: [metrics.md](metrics.md). Деплой в целом: [deploy.md](deploy.md).

## Как устроено

```mermaid
flowchart LR
  you([ты]) -->|localhost:3000| grafana

  subgraph mon[ns monitoring, tier: cluster]
    grafana[Grafana] -->|PromQL| vm[(VictoriaMetrics)]
    ksm[kube-state-metrics]
  end

  vm -->|scrape /metrics по аннотациям<br/>prometheus.io/scrape| traefik
  vm --> ksm
  vm --> rabbit
  vm --> pgexp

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

VictoriaMetrics сама ищет цели через Kubernetes API: берёт Service с аннотацией `prometheus.io/scrape: "true"` и собирает `/metrics` по адресу из `prometheus.io/port` раз в 30 секунд. Так добавлен Traefik, RabbitMQ, `postgres_exporter` и `kube-state-metrics`. Новый экспортер подключается двумя аннотациями на его Service, без правки values VictoriaMetrics.

## Кто что отдаёт

| Источник | Как | NetworkPolicy |
|---|---|---|
| Traefik | Сам, порт 9100. HTTP RED для app и idp | нет ограничений в ns `traefik` |
| RabbitMQ | Встроенный плагин `rabbitmq_prometheus`, порт 15692 | `from-monitoring` |
| PostgreSQL (`postgres`, `idp-postgres`) | Sidecar `postgres_exporter` в том же поде, порт 9187, подключается по `127.0.0.1` | `from-monitoring` |
| Поды | `kube-state-metrics` (рестарты, реплики) + cAdvisor в kubelet (CPU, память) | не нужна: идёт через Kubernetes API, не напрямую |
| app, worker, realtime | Пока не отдают: ждём код бэкенда на порту 9464 (`from-monitoring` уже пропускает) | `from-monitoring` |

## Запуск и проверка

Мониторинг ставится вместе с кластером, отдельной команды нет:

```bash
make up                 # поднимет кластер и мониторинг вместе с остальным tier: cluster
make grafana             # localhost:3000, пароль admin из Secret grafana в ns monitoring
```

Проверить, что цель собирается, без Grafana:

```bash
kubectl -n monitoring port-forward svc/victoria-metrics-victoria-metrics-single-server 8428:8428
# затем в браузере http://localhost:8428/vmui, запрос up
```

`up{...} == 1` по каждой цели значит, что VictoriaMetrics до неё дотянулась.

## Дашборд

Папка Grafana `shubcord`, дашборд "shubcord: метрики". Собран из `deploy/cluster/grafana-values.yaml`
(ключ `dashboards.shubcord.overview`), сам JSON генерирует `deploy/cluster/grafana-dashboards/gen_dashboard.py`
(см. README там же, руками JSON не редактируем). Линии SLO на панелях 5xx и p95 latency взяты из `metrics.md`.

Панели сгруппированы по источникам: HTTP app/IdP (Traefik), RabbitMQ, PostgreSQL, поды. Проверено на живом
кластере: каждая панель реально получает данные, кроме счётчиков очередей RabbitMQ — пока нет кода, который
создаёт очереди, там честный "No data".

CPU меряем относительно `request`, а не `limit`: лимита CPU у наших сервисов нет осознанно, чтобы не включать
throttling (`charts/app/templates/_helpers.tpl`, `app.containerSecurity`). Память меряем относительно `limit`,
он есть.

## Чего пока нет

- Метрик app, worker, realtime из кода: порт 9464 не открыт, пока бэкенд не допишет экспортер метрик. На дашборде это панели HTTP для app (частично, Traefik уже их видит) и всё про outbox/worker/realtime — их там пока вообще нет, добавим вместе с кодом.
- Алертов по порогам из `metrics.md`: кандидат на vmalert, отдельная задача, не входит в shu-26.
