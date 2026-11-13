# Генератор дашборда

`shubcord.json` генерируется, руками не редактируется. В релиз Grafana он попадает через
`../grafana-dashboards.yaml.gotmpl` (`readFile`), `grafana-values.yaml` его не содержит.

1. Правишь `gen_dashboard.py`.
2. Перегенерируешь `shubcord.json`:
   ```bash
   python3 deploy/cluster/grafana-dashboards/gen_dashboard.py
   ```
   С `--stdout` печатает JSON и файл не трогает.
3. Коммитишь оба файла и раскатываешь: `helmfile -f deploy/helmfile.yaml.gotmpl -l name=grafana sync`.
