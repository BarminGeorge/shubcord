# ADR-014: Курсорная пагинация истории сообщений и журнала событий

## Контекст

История сообщений канала (`GET /api/v1/servers/{id}/channels/{cid}/messages`) и журнал событий сервера (`GET /api/v1/servers/{id}/journal`) постоянно пополняются новыми записями и читаются постранично от новых к старым.

В схеме БД (`docs/db.md`) под это заложены составные индексы:
- `ix_message_channel_id_created_at_id` на `(channel_id, created_at DESC, id DESC)`;
- `ix_server_event_server_id_occurred_at_event_id` на `(server_id, occurred_at DESC, event_id DESC)`.

Нужен единый механизм пагинации без смещения страниц при вставке новых записей и без протаскивания деталей БД в HTTP-контракт.

## Альтернативы

| Вариант | Почему нет |
|---|---|
| Offset-пагинация (`OFFSET / LIMIT`) | При появлении новых сообщений границы страниц смещаются (дубли на клиенте), а большой `OFFSET` требует сканирования и отбрасывания строк |
| Курсор только по `id` (`before={id}`) | Идентификаторы — случайные UUIDv4 без встроенного времени; для фильтрации пришлось бы делать дополнительный запрос за временем записи |
| Внешняя библиотека (`MR.EntityFrameworkCore.KeysetPagination`) | Для одного направления обхода (`(CursorAt, Id) DESC`) даёт лишнюю зависимость там, где достаточно одного компактного метода расширения `IQueryable<T>` |

## Решение

1. **Keyset pagination по паре `(CursorAt, Id)`:**
   Записи сортируются по времени убыванию и `Id` убыванию (tie-breaker при совпадении timestamp). Следующая страница выбирается предикатом:
   `cursorAt < after.CursorAt || (cursorAt == after.CursorAt && cursorId < after.Id)`.
   Плоские списки малого объёма (серверы пользователя, каналы, участники, инвайты) в MVP возвращаются без пагинации.

2. **Непрозрачный Base64Url-курсор (`ICursorCodec` / `CursorCodec`):**
   В query-параметре `?cursor={token}&limit={limit}` передаётся Base64Url-кодированный JSON `CursorPayload(Version, CursorAt, Id)` (текущая версия — `1`, лимит длины токена — `1024` символа). Некорректный токен возвращает ошибку валидации `cursor.invalid`.

3. **Чтение страницы с `limit + 1` (`CursorPageReader`):**
   - `DefaultPageSize` нормализует `limit`: для сообщений `Default = 50, Max = 100`, для журнала `Default = 50, Max = 200`.
   - `CursorPageReader` запрашивает у репозитория `Take = size + 1`. Если вернулось больше `size` записей, `HasMore = true`, лишний элемент отбрасывается, а `NextCursor` кодируется по последнему элементу страницы (`ICursorItem.CursorAt`, `ICursorItem.CursorId`). Иначе `HasMore = false`, `NextCursor = null`.

4. **Применение курсора в EF Core (`CursorQueryExtensions.ApplyCursorPage`):**
   В `app.Infrastructure.Persistence` общий метод расширения `ApplyCursorPage` строит LINQ-выражение по селекторам времени и идентификатора, применяет `OrderByDescending(...).ThenByDescending(...)` и `Take(...)`.

## Почему

- Запросы используют составные индексы PostgreSQL без `OFFSET` и без дополнительных чтений по `Id`.
- Приход новых сообщений или событий не сдвигает уже открытую историю при дозагрузке вверх.
- Логика курсора и расчёта `HasMore` / `NextCursor` изолирована в `app.Application.Pagination`, а EF-предикат переиспользуется между `ChannelMessageReadRepository` и `ServerJournalReadRepository` без сторонних пакетов.

## Последствия

- В `app.Application.Pagination` живут `ICursorCodec`, `CursorCodec`, `CursorPageReader`, `CursorPageQuery`, `CursorPagedResult<T>`, `ICursorItem` и `DefaultPageSize`.
- В `app.Infrastructure.Persistence` живёт `CursorQueryExtensions.ApplyCursorPage`.
- Ответы пагинированных эндпоинтов возвращают `{ items, nextCursor, hasMore }`.
