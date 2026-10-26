# Shubcord — схема базы данных

![Схема работы Shubcord](assets/db.png)

## Ссылка на схему
https://www.drawdb.app/share/D1JxKNTmrRYinAnLmtxu9ezw

## Индексы
* B-Tree index на столбцы (issuer, subject) в user. Создается автоматически при создании ограничения уникальности на эти столбцы
* B-Tree index на столбцы (created_at, id) в channel.