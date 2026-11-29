# Внешние интеграции

`AppUserDirectory` вызывает внутренний API app с общим ключом.
`RealtimeEventConsumer` получает события из `shubcord-realtime` и передаёт
их в SignalR. Потребитель перепроверяет членство в app при вступлении и выходе.

[API app](../../../../docs/app/api.md) и [контракт RabbitMQ](../../../../docs/messaging/api.md)
