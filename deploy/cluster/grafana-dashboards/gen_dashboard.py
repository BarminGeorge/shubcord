import json

def thresholds(*steps, unit=None, color_normal="green"):
    fc = {"thresholds": {"mode": "absolute",
                          "steps": [{"color": color_normal, "value": None}] +
                                    [{"color": c, "value": v} for v, c in steps]}}
    if unit:
        fc["unit"] = unit
    return fc

DS = {"type": "prometheus", "uid": "$datasource"}

panels = []
pid = 0
y = 0
col = 0          # 0 — левая половина свободна, 1 — занята одной панелью без пары
pending_h = 0    # высота той самой непарной левой панели, чтобы не наехать на неё

def row(title):
    global pid, y, col, pending_h
    if col == 1:
        # слева висит непарная панель — сначала закрыть её ряд, иначе заголовок
        # следующей секции встанет на тот же y и наедет на неё
        y += pending_h
        col, pending_h = 0, 0
    pid += 1
    panels.append({"id": pid, "type": "row", "title": title,
                    "gridPos": {"x": 0, "y": y, "w": 24, "h": 1}, "collapsed": False})
    y += 1

def panel(title, targets, w=12, h=8, fieldConfig=None, ptype="timeseries", desc=""):
    global pid, y, col, pending_h
    x = col * 12
    pid += 1
    p = {
        "id": pid, "type": ptype, "title": title, "description": desc,
        "datasource": DS,
        "gridPos": {"x": x, "y": y, "w": w, "h": h},
        "targets": [
            {"expr": expr, "legendFormat": legend, "refId": chr(65 + i), "datasource": DS}
            for i, (expr, legend) in enumerate(targets)
        ],
        "fieldConfig": {"defaults": fieldConfig or {}, "overrides": []},
    }
    panels.append(p)
    if col == 0:
        col, pending_h = 1, h
    else:
        # вторая панель в ряду закрывает его: сдвигаем y на максимум из двух
        # высот, а не просто на h — если высоты разные, более высокая не обрежется
        y += max(h, pending_h)
        col, pending_h = 0, 0

# --- HTTP: app и IdP (Traefik) ---
row("HTTP: app и IdP (Traefik)")

panel("Запросы в секунду", [
    ('sum(rate(traefik_service_requests_total{service=~".*-app-[0-9]+@.*"}[5m]))', "app"),
    ('sum(rate(traefik_service_requests_total{service=~".*-idp-[0-9]+@.*"}[5m]))', "idp"),
], fieldConfig={"unit": "reqps"})

panel("Доля ответов 5xx — SLO 99.5%, SLA 99%", [
    ('sum(rate(traefik_service_requests_total{service=~".*-app-[0-9]+@.*",code=~"5.."}[5m]))'
     ' / sum(rate(traefik_service_requests_total{service=~".*-app-[0-9]+@.*"}[5m]))', "app"),
    ('sum(rate(traefik_service_requests_total{service=~".*-idp-[0-9]+@.*",code=~"5.."}[5m]))'
     ' / sum(rate(traefik_service_requests_total{service=~".*-idp-[0-9]+@.*"}[5m]))', "idp"),
], fieldConfig=thresholds((0.005, "red"), unit="percentunit"),
   desc="Линия красного порога — граница SLO (доля 5xx не больше 0.5%).")

panel("Время ответа, p95 — SLO 95% быстрее 500 мс", [
    ('histogram_quantile(0.95, sum(rate(traefik_service_request_duration_seconds_bucket'
     '{service=~".*-app-[0-9]+@.*"}[5m])) by (le))', "app"),
    ('histogram_quantile(0.95, sum(rate(traefik_service_request_duration_seconds_bucket'
     '{service=~".*-idp-[0-9]+@.*"}[5m])) by (le))', "idp"),
], fieldConfig=thresholds((0.5, "red"), unit="s"),
   desc="Линия красного порога — граница SLO (500 мс).")

# --- RabbitMQ ---
row("RabbitMQ")

panel("Длина очередей — порог 1000 за 5 мин", [
    ("sum(rabbitmq_queue_messages) by (queue)", "{{queue}}"),
], fieldConfig=thresholds((1000, "red")))

panel("Сообщения в DLQ (*_error) — порог > 0", [
    ('sum(rabbitmq_queue_messages{queue=~".*_error"}) by (queue)', "{{queue}}"),
], fieldConfig=thresholds((1, "red")))

panel("Получатели очереди — порог 0 дольше 1 мин", [
    ("min(rabbitmq_queue_consumers) by (queue)", "{{queue}}"),
], fieldConfig=thresholds((0.5, "green"), color_normal="red"))

panel("Память и диск RabbitMQ: сработала аварийная отметка", [
    ("rabbitmq_alarms_memory_used_watermark", "память"),
    ("rabbitmq_alarms_free_disk_space_watermark", "диск"),
], ptype="stat", fieldConfig=thresholds((1, "red")), h=6,
   desc="0 — в норме, 1 — RabbitMQ перестал принимать сообщения.")

# --- PostgreSQL ---
row("PostgreSQL")

panel("Занятые соединения — порог 80%", [
    ('sum by (service) (pg_stat_database_numbackends)'
     ' / on (service) group_left sum by (service) (pg_settings_max_connections)', "{{service}}"),
], fieldConfig=thresholds((0.8, "red"), unit="percentunit"))

panel("Размер базы", [
    ("sum(pg_database_size_bytes) by (service, datname)", "{{service}}/{{datname}}"),
], fieldConfig={"unit": "bytes"})

# --- Поды ---
row("Поды")

panel("CPU — доля от запроса (лимита CPU у нас нет), порог 80% за 10 мин", [
    ('sum by (pod) (rate(container_cpu_usage_seconds_total{container!="",container!="POD"}[5m]))'
     ' / on (pod) group_left sum by (pod) (kube_pod_container_resource_requests{resource="cpu"})', "{{pod}}"),
], fieldConfig=thresholds((0.8, "red"), unit="percentunit"))

panel("Память — доля от лимита, порог 80% за 10 мин", [
    ('sum by (pod) (container_memory_working_set_bytes{container!="",container!="POD"})'
     ' / on (pod) group_left sum by (pod) (kube_pod_container_resource_limits{resource="memory"})', "{{pod}}"),
], fieldConfig=thresholds((0.8, "red"), unit="percentunit"))

panel("Рестарты за час — порог > 3", [
    ("sum by (pod) (increase(kube_pod_container_status_restarts_total[1h]))", "{{pod}}"),
], fieldConfig=thresholds((3, "red")))

panel("Доступные реплики — доля от желаемых, порог 0 дольше 1 мин", [
    ("kube_deployment_status_replicas_available / kube_deployment_spec_replicas", "{{deployment}}"),
], fieldConfig=thresholds((0.999, "green"), unit="percentunit", color_normal="red"))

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

print(json.dumps(dashboard, ensure_ascii=False, indent=2))
