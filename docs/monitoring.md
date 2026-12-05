# Мониторинг

Сбор метрик: [ADR-012](adr/infra/012-metrics.md). Что и зачем собираем: [metrics.md](metrics.md). Трассировки: [tracing.md](tracing.md). Деплой в целом: [deploy.md](deploy.md).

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
  vm -->|kubelet :10250, nodes/metrics| cadvisor[cAdvisor в kubelet]

  subgraph traefikns[ns traefik]
    traefik[Traefik :9100]
  end

  subgraph env[ns shubcord-stage / shubcord-prod]
    rabbit[RabbitMQ :15692<br/>встроенный плагин]
    pgexp[postgres-exporter / idp-postgres-exporter :9187] -->|5432| pg[(postgres / idp-postgres)]
    np[NetworkPolicy from-monitoring:<br/>порт metrics только из ns monitoring]
  end
```

VictoriaMetrics сама ищет цели через Kubernetes API раз в 30 секунд. Цель включается аннотацией `prometheus.io/scrape: "true"`, порт берётся из `prometheus.io/port`:

- задание `kubernetes-service-endpoints` смотрит аннотации на Service: RabbitMQ, `postgres_exporter`, `kube-state-metrics`;
- задание `kubernetes-pods` смотрит аннотации на поде: Traefik, чарт ставит их сам.

Из всех портов цели остаётся только порт из аннотации (`keep_if_equal`), иначе на каждый порт Service получалась бы своя копия цели. Новый экспортер подключается аннотациями, values VictoriaMetrics править не нужно. Метрики хранятся 31 день, чтобы окно SLO в 30 дней помещалось целиком. Правки самих заданий VictoriaMetrics перечитывает без рестарта (`promscrape.configCheckInterval`).

У `kubernetes-service-endpoints` включён `honor_labels`: `kube-state-metrics` отдаёт метрики про поды всех namespace, и метка `namespace` должна остаться от пода, а не от самого `kube-state-metrics`. Иначе stage и prod сложатся в одну линию.

## Кто что отдаёт

| Источник | Как | NetworkPolicy |
|---|---|---|
| Traefik | Сам, порт 9100. HTTP RED для app и idp по метрикам роутеров (`addRoutersLabels`): в метрики сервисов не попадает 503, который Traefik отдаёт, когда у бэкенда нет подов. У каждого бэкенда свой HTTPRoute, поэтому имя бэкенда видно в имени роутера. Корзины времени ответа заданы в `traefik-values.yaml`, среди них есть 0.5 с под SLO | нет ограничений в ns `traefik` |
| RabbitMQ | Встроенный плагин `rabbitmq_prometheus`, порт 15692. `/metrics` отдаёт только суммы по брокеру, поэтому очереди собирает отдельное задание `rabbitmq-queues` с `/metrics/detailed`. Аварийная отметка памяти считается от лимита контейнера (`rabbitmq.memoryLimitMi`), а не от памяти узла | `from-monitoring` |
| PostgreSQL (`postgres`, `idp-postgres`) | Отдельный Deployment `<база>-exporter`, порт 9187, ходит в базу через её Service. Отдельно, а не в поде базы: упавший экспортер не должен снимать базу с трафика | `from-monitoring`, к базе пускают `postgres` и `idp-postgres` |
| Поды | `kube-state-metrics` (рестарты, реплики, размер PVC) и cAdvisor в kubelet (CPU, память). cAdvisor собирается напрямую с kubelet на 10250, право только `nodes/metrics`. Сертификат kubelet на minikube самоподписанный, поэтому без проверки сертификата | не нужна: kubelet и `kube-state-metrics` вне namespace окружений |
| app, worker, realtime | Сами, `/metrics` на порту 9464 через OpenTelemetry Prometheus exporter. app отдаёт бизнес-метрики, outbox и пул Npgsql; worker — обработку событий и задержку проекции; realtime — рассылку и соединения | `from-monitoring` |

## Запуск и проверка

Мониторинг ставится вместе с кластером, отдельной команды нет:

```bash
make up        # кластер и мониторинг вместе с остальным tier: cluster
make grafana   # localhost:3000, пароль admin из Secret grafana в ns monitoring
make metrics   # localhost:8428/vmui, сырые метрики без Grafana
```

В vmui запрос `up`: значение 1 по каждой цели значит, что VictoriaMetrics до неё дотянулась.

Служебная страница реплики app: `http://<домен>/api/v1/instance`. Она показывает под,
версию, uptime, память, адрес экспортёра `/metrics` текстом и ссылку «JSON реплики»,
обновляется каждые 5 секунд. Если открывать её через несколько реплик, в заголовке
меняется имя пода — так видно, что балансировка работает. JSON для автоматизации:
`?format=json`.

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
| Поды | CPU узла от доступных ядер, CPU подов в ядрах, память от лимита, рестарты, доступные реплики Deployment и StatefulSet |
| Бизнес | Бизнес-события и сообщения в секунду, длина сообщения, текущее число пользователей, серверов, каналов и сообщений |
| Outbox и PostgreSQL | Задачи в outbox и возраст старейшего события, ожидание соединения и ошибки команд Npgsql |
| worker | Обработанные и упавшие события, длительность обработки и задержка проекции |
| realtime | Рассылка событий, задержка чата, активные соединения и ошибки рассылки |

Пороги и цели взяты из `metrics.md`. Все линии разбиты по namespace.

Лимита CPU у наших сервисов нет осознанно, чтобы не включать throttling (`charts/app/templates/_helpers.tpl`,
`app.containerSecurity`). Поэтому CPU подов показываем в ядрах без порога: доля от `request` всегда выше 100%,
ведь `request` только резерв, и ни о чём не говорит. Порог 80% стоит на CPU узла: выше него поды начинают
отбирать CPU друг у друга. Ядра узла берутся из квоты его cgroup (у minikube это `--cpus=4`), а если квоты
нет, то все ядра машины. Kubernetes на minikube видит все ядра хоста, поэтому его `capacity` не годится.
Память меряем относительно `limit`, он есть.

## Чего пока нет

- Заполненности диска RabbitMQ в процентах: kubelet не отдаёт статистику томов hostPath, а у minikube тома такие. На дашборде есть только сработавшая отметка диска. Для PostgreSQL берём размер баз к размеру PVC.
- Алертов по порогам из `metrics.md`: кандидат на vmalert, отдельная задача, не входит в shu-26.
