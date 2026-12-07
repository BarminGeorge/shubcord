import json
import pathlib
import sys

OUT = pathlib.Path(__file__).resolve().parent / "shubcord.json"

DS = {"type": "prometheus", "uid": "$datasource"}
IDP = "idp-zitadel(?:-login)?"


def thresholds(*steps, unit=None, base="green", line=True, decimals=None):
    fc = {"thresholds": {"mode": "absolute",
                         "steps": [{"color": base, "value": None}] +
                                  [{"color": c, "value": v} for v, c in steps]}}
    if line:
        fc["custom"] = {"thresholdsStyle": {"mode": "line"}}
    if unit:
        fc["unit"] = unit
    if decimals is not None:
        fc["decimals"] = decimals
    return fc


def traefik(fn, metric, svc, rng, extra=""):
    return (f'label_replace({fn}({metric}{{router=~"httproute-.+-{svc}-gw-.*"{extra}}}[{rng}]), '
            f'"namespace", "$1", "router", "httproute-(.+)-{svc}-gw-.*")')


def pg(expr):
    return f'label_replace({expr}, "db", "$1", "service", "(.+)-exporter")'


def by_ns(expr):
    return f"sum by (namespace) ({expr})"


def max_by_ns(expr):
    return f"max by (namespace) ({expr})"


def realtime_http(metric, extra="", group="namespace"):
    selector = 'http_route=~"/hub(/ticket)?"' if not extra else f'{extra},http_route=~"/hub(/ticket)?"'
    return f"sum by ({group}) (rate({metric}{{{selector}}}[5m]))"


def http_error_ratio(svc, rng):
    total = by_ns(traefik("increase", "traefik_router_requests_total", svc, rng))
    errors = by_ns(traefik("increase", "traefik_router_requests_total", svc, rng, ',code=~"5.."'))
    return f"({errors} or {total} * 0) / {total}"


def http_fast_ratio(svc, rng):
    fast = by_ns(traefik("increase", "traefik_router_request_duration_seconds_bucket", svc, rng, ',le="0.5"'))
    total = by_ns(traefik("increase", "traefik_router_request_duration_seconds_count", svc, rng))
    return f"{fast} / {total}"


panels = []
pid = 0
y = 0
col = 0
pending_h = 0


def row(title):
    global pid, y, col, pending_h
    if col == 1:
        y += pending_h
        col, pending_h = 0, 0
    pid += 1
    panels.append({"id": pid, "type": "row", "title": title,
                   "gridPos": {"x": 0, "y": y, "w": 24, "h": 1}, "collapsed": False})
    y += 1


def panel(title, targets, h=8, fieldConfig=None, ptype="timeseries", desc=""):
    global pid, y, col, pending_h
    pid += 1
    p = {
        "id": pid, "type": ptype, "title": title, "description": desc,
        "datasource": DS,
        "gridPos": {"x": col * 12, "y": y, "w": 12, "h": h},
        "targets": [
            {"expr": expr, "legendFormat": legend, "refId": chr(65 + i), "datasource": DS}
            for i, (expr, legend) in enumerate(targets)
        ],
        "fieldConfig": {"defaults": fieldConfig or {}, "overrides": []},
    }
    if ptype == "stat":
        p["options"] = {"colorMode": "background", "graphMode": "none", "textMode": "value_and_name",
                        "reduceOptions": {"calcs": ["lastNotNull"], "fields": "", "values": False}}
    panels.append(p)
    if col == 0:
        col, pending_h = 1, h
    else:
        y += max(h, pending_h)
        col, pending_h = 0, 0

row("SLO и SLA за 30 дней (HTTP через Traefik)")

panel("Доля запросов без 5xx: SLO 99,5%, SLA 99%", [
    (f"1 - {http_error_ratio('app', '30d')}", "{{namespace}} app"),
    (f"1 - {http_error_ratio(IDP, '30d')}", "{{namespace}} idp"),
], ptype="stat", h=6,
   fieldConfig=thresholds((0.99, "orange"), (0.995, "green"), base="red",
                          unit="percentunit", line=False, decimals=2),
   desc="Зелёный: SLO соблюдается. Оранжевый: SLO нарушен, SLA ещё нет. Красный: нарушен SLA. Окно 30 дней; пока история метрик короче, доля считается по всей имеющейся истории.")

panel("Доля запросов быстрее 500 мс: SLO 95%", [
    (http_fast_ratio("app", "30d"), "{{namespace}} app"),
    (http_fast_ratio(IDP, "30d"), "{{namespace}} idp"),
], ptype="stat", h=6,
   fieldConfig=thresholds((0.95, "green"), base="red", unit="percentunit", line=False, decimals=2),
   desc="Зелёный: SLO соблюдается. SLA для времени ответа нет. Окно 30 дней; пока история метрик короче, доля считается по всей имеющейся истории.")

row("HTTP: app и IdP (Traefik)")

panel("Запросы в секунду", [
    (by_ns(traefik("rate", "traefik_router_requests_total", "app", "5m")), "{{namespace}} app"),
    (by_ns(traefik("rate", "traefik_router_requests_total", IDP, "5m")), "{{namespace}} idp"),
], fieldConfig={"unit": "reqps"})

panel("Доля ответов 5xx за 5 минут: SLO 0,5%, SLA 1%", [
    (http_error_ratio("app", "5m"), "{{namespace}} app"),
    (http_error_ratio(IDP, "5m"), "{{namespace}} idp"),
], fieldConfig=thresholds((0.005, "orange"), (0.01, "red"), unit="percentunit"),
   desc="Оранжевая линия: граница SLO. Красная: граница SLA.")

panel("Время ответа, p95: SLO 95% быстрее 500 мс", [
    ("histogram_quantile(0.95, sum by (namespace, le) ("
     + traefik("rate", "traefik_router_request_duration_seconds_bucket", "app", "5m") + "))", "{{namespace}} app"),
    ("histogram_quantile(0.95, sum by (namespace, le) ("
     + traefik("rate", "traefik_router_request_duration_seconds_bucket", IDP, "5m") + "))", "{{namespace}} idp"),
], fieldConfig=thresholds((0.5, "red"), unit="s"),
   desc="Красная линия: граница SLO. p95 ниже неё значит, что 95% запросов быстрее 500 мс.")

row("RabbitMQ")

panel("Длина очередей: порог 1000", [
    ('sum by (namespace, queue) (rabbitmq_detailed_queue_messages{queue!~".*_(error|skipped)"})',
     "{{namespace}}/{{queue}}"),
], fieldConfig=thresholds((1000, "red")))

panel("Сообщения в DLQ (*_error): порог больше 0", [
    ('sum by (namespace, queue) (rabbitmq_detailed_queue_messages{queue=~".*_error"})',
     "{{namespace}}/{{queue}}"),
], fieldConfig=thresholds((1, "red")))

panel("Получатели очереди: порог 0", [
    ('min by (namespace, queue) (rabbitmq_detailed_queue_consumers{queue!~".*_(error|skipped)"})',
     "{{namespace}}/{{queue}}"),
], fieldConfig=thresholds((0.5, "green"), base="red"),
   desc="Очереди *_error и *_skipped никто не читает по замыслу MassTransit, их не показываем.")

panel("Память RabbitMQ, доля от аварийной отметки: порог 80%", [
    ("sum by (namespace) (rabbitmq_process_resident_memory_bytes)"
     " / sum by (namespace) (rabbitmq_resident_memory_limit_bytes)", "{{namespace}}"),
], fieldConfig=thresholds((0.8, "red"), unit="percentunit"),
   desc="На отметке 100% RabbitMQ перестаёт принимать сообщения.")

panel("Аварийные отметки RabbitMQ", [
    ("sum by (namespace) (rabbitmq_alarms_memory_used_watermark)", "{{namespace}} память"),
    ("sum by (namespace) (rabbitmq_alarms_free_disk_space_watermark)", "{{namespace}} диск"),
], ptype="stat", h=6, fieldConfig=thresholds((1, "red"), line=False),
   desc="0: в норме. 1: RabbitMQ перестал принимать сообщения.")

row("PostgreSQL")

panel("Занятые соединения: порог 80%", [
    (pg("sum by (namespace, service) (pg_stat_database_numbackends)"
        " / on (namespace, service) sum by (namespace, service) (pg_settings_max_connections)"),
     "{{namespace}}/{{db}}"),
], fieldConfig=thresholds((0.8, "red"), unit="percentunit"))

panel("Размер баз, доля от тома: порог 80%", [
    (pg("sum by (namespace, service) (pg_database_size_bytes)")
     + " / on (namespace, db) group_left label_replace("
     'kube_persistentvolumeclaim_resource_requests_storage_bytes{persistentvolumeclaim=~"data-.+-0"},'
     ' "db", "$1", "persistentvolumeclaim", "data-(.+)-0")',
     "{{namespace}}/{{db}}"),
], fieldConfig=thresholds((0.8, "red"), unit="percentunit"),
   desc="Размер всех баз сервера к размеру его PVC. WAL и служебные файлы сюда не входят.")

row("Поды")

panel("CPU узла, доля от доступных ядер: порог 80%", [
    ('sum by (instance) (rate(container_cpu_usage_seconds_total{id="/"}[5m]))'
     ' / (sum by (instance) (container_spec_cpu_quota{id="/"} / container_spec_cpu_period{id="/"})'
     ' or sum by (instance) (machine_cpu_cores))',
     "{{instance}}"),
], fieldConfig=thresholds((0.8, "red"), unit="percentunit"),
   desc="Ядра узла берутся из его квоты CPU, а если её нет, то все ядра машины. "
        "Выше порога поды начинают отбирать CPU друг у друга.")

panel("CPU подов, ядра", [
    ('sum by (namespace, pod) (rate(container_cpu_usage_seconds_total{container!="",container!="POD"}[5m]))',
     "{{namespace}}/{{pod}}"),
], fieldConfig={"unit": "none", "decimals": 2},
   desc="Порога нет: лимита CPU у подов нет сознательно, request только резерв, "
        "под может тратить больше. Перегрузку показывает панель CPU узла.")

panel("Память, доля от лимита: порог 80%", [
    ('sum by (namespace, pod) (container_memory_working_set_bytes{container!="",container!="POD"})'
     ' / on (namespace, pod) sum by (namespace, pod) (kube_pod_container_resource_limits{resource="memory"})',
     "{{namespace}}/{{pod}}"),
], fieldConfig=thresholds((0.8, "red"), unit="percentunit"))

panel("Рестарты за час: порог больше 3", [
    ("sum by (namespace, pod) (increase(kube_pod_container_status_restarts_total[1h]))",
     "{{namespace}}/{{pod}}"),
], fieldConfig=thresholds((3, "red")))

panel("Доступные реплики: порог 0", [
    ("kube_deployment_status_replicas_available", "{{namespace}}/{{deployment}}"),
    ("kube_statefulset_status_replicas_ready", "{{namespace}}/{{statefulset}}"),
], fieldConfig=thresholds((0.5, "green"), base="red"))

row("Бизнес: события")

panel("Бизнес-события в секунду", [
    ('sum by (namespace, event) (rate(shubcord_business_events_total[5m]))',
     "{{namespace}}/{{event}}"),
], fieldConfig={"unit": "ops"},
   desc="События домена, записанные в outbox вместе с бизнес-данными: серверы, каналы, приглашения, участники и сообщения.")

panel("Сообщения в секунду", [
    ('sum by (namespace) (rate(shubcord_business_events_total{event="message.created"}[5m]))',
     "{{namespace}}"),
], fieldConfig={"unit": "ops"})

panel("Длина сообщения, p95", [
    ('histogram_quantile(0.95, sum by (namespace, le) (rate(shubcord_business_message_length_bucket[5m])))',
     "{{namespace}}"),
], fieldConfig={"unit": "none", "decimals": 0})

panel("Всего пользователей, серверов, каналов и сообщений", [
    (max_by_ns("shubcord_business_users"), "{{namespace}} пользователи"),
    (max_by_ns("shubcord_business_servers"), "{{namespace}} серверы"),
    (max_by_ns("shubcord_business_channels"), "{{namespace}} каналы"),
    (max_by_ns("shubcord_business_members"), "{{namespace}} участники"),
    (max_by_ns("shubcord_business_messages"), "{{namespace}} сообщения"),
], ptype="stat", h=6,
   desc="Текущее состояние базы app. Значения обновляются раз в 30 секунд.")

row("Приложение: outbox и PostgreSQL")

panel("Задач в outbox: порог 1000", [
    (max_by_ns("shubcord_outbox_pending"), "{{namespace}}"),
], fieldConfig=thresholds((1000, "red")))

panel("Возраст старейшего события в outbox: порог 30 с", [
    (max_by_ns("shubcord_outbox_oldest_age_seconds"), "{{namespace}}"),
], fieldConfig=thresholds((30, "red"), unit="s"))

panel("Ожидание соединения: порог больше 0", [
    ('sum by (namespace) ({__name__=~"db_client_connections_pending_requests(_total)?"})',
     "{{namespace}}"),
], fieldConfig=thresholds((1, "red")))

panel("Ошибки команд БД", [
    ('sum by (namespace) (rate({__name__=~"db_client_commands_failed(_total)?"}[5m]))',
     "{{namespace}}"),
], fieldConfig=thresholds((0.001, "red"), unit="ops"),
   desc="Счётчик Npgsql считает все упавшие команды, включая нарушения уникальности.")

row("Worker")

panel("События worker в секунду", [
    ("sum by (namespace, event) (rate(shubcord_worker_events_total[5m]))",
     "{{namespace}}/{{event}}"),
], fieldConfig={"unit": "ops"})

panel("Упавшие обработки worker", [
    ("sum by (namespace, event) (rate(shubcord_worker_failures_total[5m]))",
     "{{namespace}}/{{event}}"),
], fieldConfig=thresholds((0.001, "red"), unit="ops"),
   desc="События, которые ушли в error-очередь после всех повторов.")

panel("Длительность обработки worker, p95", [
    ('histogram_quantile(0.95, sum by (namespace, le) (rate(shubcord_worker_duration_seconds_bucket[5m])))',
     "{{namespace}}"),
], fieldConfig=thresholds((1, "red"), unit="s"))

panel("Задержка проекции worker, p95", [
    ('histogram_quantile(0.95, sum by (namespace, le) (rate(shubcord_worker_projection_lag_seconds_bucket[5m])))',
     "{{namespace}}"),
], fieldConfig=thresholds((1, "red"), unit="s"))

row("Realtime")

panel("HTTP realtime: запросы в секунду", [
    (realtime_http("http_server_request_duration_seconds_count"), "{{namespace}}"),
], fieldConfig={"unit": "reqps"})

panel("HTTP realtime: доля ответов 5xx", [
    ('(' + realtime_http("http_server_request_duration_seconds_count", 'http_response_status_code=~"5.."')
     + " or " + realtime_http("http_server_request_duration_seconds_count") + " * 0)"
     + " / " + realtime_http("http_server_request_duration_seconds_count"),
     "{{namespace}}"),
], fieldConfig=thresholds((0.005, "orange"), (0.01, "red"), unit="percentunit"))

panel("HTTP realtime: время ответа, p95", [
    ('histogram_quantile(0.95, ' + realtime_http("http_server_request_duration_seconds_bucket", group="namespace, le") + ')',
     "{{namespace}}"),
], fieldConfig=thresholds((0.5, "red"), unit="s"))

panel("События realtime в секунду", [
    ("sum by (namespace, event) (rate(shubcord_realtime_sends_total[5m]))",
     "{{namespace}}/{{event}}"),
], fieldConfig={"unit": "ops"})

panel("Задержка чата, p95", [
    ('histogram_quantile(0.95, sum by (namespace, le) (rate(shubcord_realtime_message_delay_seconds_bucket[5m])))',
     "{{namespace}}"),
], fieldConfig=thresholds((1, "red"), unit="s"))

panel("Активные соединения", [
    ("sum by (namespace) (shubcord_realtime_connections)", "{{namespace}}"),
])

panel("Ошибки рассылки realtime", [
    ("sum by (namespace) (rate(shubcord_realtime_consume_errors_total[5m]))", "{{namespace}}"),
], fieldConfig=thresholds((0.001, "red"), unit="ops"))

dashboard = {
    "title": "shubcord: метрики",
    "uid": "shubcord-metrics",
    "schemaVersion": 39,
    "version": 1,
    "refresh": "30s",
    "time": {"from": "now-6h", "to": "now"},
    "tags": ["shubcord"],
    "templating": {"list": [{
        "name": "datasource", "type": "datasource", "query": "prometheus",
        "current": {}, "hide": 0,
    }]},
    "panels": panels,
}

text = json.dumps(dashboard, ensure_ascii=False, indent=2) + "\n"

if "--stdout" in sys.argv:
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stdout.write(text)
else:
    OUT.write_text(text, encoding="utf-8", newline="\n")
    print(f"записано в {OUT}")
