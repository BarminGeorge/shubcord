# worker — API

`worker` не имеет публичного API. Он читает события и обновляет счётчики. RabbitMQ — брокер сообщений.

```mermaid
flowchart LR
    mq[(RabbitMQ)] -->|события сообщений| w[worker]
    w --> db[(PostgreSQL)]
```