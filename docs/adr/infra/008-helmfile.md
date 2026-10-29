# ADR-008: Установка релизов через helmfile

## Контекст

В ADR-004 helmfile отклонён: релизов было два, хватало скрипта. Теперь их пять: `traefik`, `victoria-logs`, `vector` (`cluster.sh`) и `infra`, `app` (`deploy.sh`), впереди ещё Prometheus, Jaeger и Zitadel. Версии чартов, `helm repo add`, порядок и ожидания размазаны по bash, состояние кластера по файлам не видно.

## Альтернативы

| Вариант | Почему нет |
|---|---|
| Оставить скрипты | Каждый релиз это ручной `helm upgrade` с флагами, без diff перед выкаткой |
| Umbrella-чарт | Подчарты ставятся одним релизом, нельзя дождаться `infra` перед `app` |
| Argo CD / Flux | Оператор в кластере, лишняя память в minikube и отдельная настройка доступа к репозиторию |
| `helmfile apply` в скриптах | Ставит только релизы с diff: релиз в статусе `failed` без изменений в манифестах не перевыкатывается |

## Решение

`deploy/helmfile.yaml.gotmpl` описывает все релизы: репозитории, версии чартов, values, порядок через `needs`. Окружения `stage` и `prod` выбираются флагом `-e`, кластерные релизы отмечены `tier: cluster`, релизы окружения `tier: app`.

Скрипты выкатывают через `sync`, как раньше `helm upgrade --install`. `diff` запускается руками:

```bash
helmfile -f deploy/helmfile.yaml.gotmpl -e stage -l tier=app diff
helmfile -f deploy/helmfile.yaml.gotmpl -e stage -l tier=app sync
```

## Почему

- Все релизы и версии в одном файле.
- `diff` показывает, что изменится в кластере, до выкатки.
- Работает поверх тех же чартов и values, переписывать ничего не нужно.

## Последствия

- Нужен `helmfile` v1, для `diff` ещё плагин `helm-diff`.
- CRD Gateway API, проверка секретов и вывод логов `migrate` остаются в `cluster.sh` и `deploy.sh`.
