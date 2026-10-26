# Shubcord — схема базы данных

![Схема работы Shubcord](assets/db.png)

## Ссылка на схему
https://www.drawdb.app/share/D1JxKNTmrRYinAnLmtxu9ezw

## Типы данных
* ID - INTEGER. Для MVP достаточно
* Временные отметки - TIMESTAMPTZ. Нужно хранить информацию о времени, дате и часовом поясе
* Имена пользователя, сервера, канала - VARCHAR(n). Ограничение по длине в domain.md
* Тело сообщения - TEXT. Более подходит по семантике + можно свободно менять ограничение по длине сообщения

## Индексы
* B-Tree index на (issuer, subject) в user. Создается автоматически при создании ограничения уникальности на эти столбцы. Нужен для поиска пользователя по ключу (issuer, subject) во время аутентификации.
* B-Tree index на (channel_id, author_id, client_message_id) в message. Создается автоматически при создании ограничения уникальности на эти столбцы. Нужен для поиска сообщения (channel_id, author_id, client_message_id) при повторной отправке сообщения пользователем.
* B-Tree index на столбцы (created_at, id) в channel. Нужен для сортировки каналов.

## Outbox
Используем встроенную реализацию в MassTransit. Библиотека предоставляет три фиксированные сущности:
* InboxState
* OutboxMessage
* OutboxState