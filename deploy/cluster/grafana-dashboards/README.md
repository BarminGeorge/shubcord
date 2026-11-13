# Генератор дашборда

Дашборд в `grafana-values.yaml` (ключ `dashboards.shubcord.overview.json`) не редактируется
руками. Чтобы изменить панели:

1. Правишь `gen_dashboard.py`.
2. Печатает JSON дашборда в stdout, пересобираешь `grafana-values.yaml`:
   ```bash
   python3 deploy/cluster/grafana-dashboards/gen_dashboard.py > /tmp/dashboard.json
   ```
3. Вставляешь результат в `grafana-values.yaml` под `dashboards.shubcord.overview.json: |`,
   с отступом в 8 пробелов (6 пробелов у `json: |` + 2 за блок).
4. Проверяешь: `helm template grafana grafana-community/grafana -f deploy/cluster/grafana-values.yaml | grep -A5 'overview.json'`.
