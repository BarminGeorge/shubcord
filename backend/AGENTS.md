# Backend

Действует только внутри `backend/` вместе с корневым `AGENTS.md`.
Команды ниже выполняются из `backend/shubcord/`.

## Разработка

- Текущий target framework — `net8.0`; не меняй его и версии пакетов
  попутно с реализацией фичи.
- Проекты сгруппированы по сервисам: `app/` (`app.*`), `worker/` (`worker.*`),
  `realtime/` (`realtime.*`), общие контракты — `shared/shubcord.Contracts`.
- `app.Host` — точка сборки приложения и регистрации зависимостей;
  HTTP-контроллеры и middleware относятся к `app.WebAPI`, сценарии —
  к `app.Application`, доменная логика — к `app.Domain`, внешние интеграции —
  к `app.Infrastructure`. Сохраняй направление существующих `ProjectReference`:
  Domain не зависит от остальных слоёв, Application не зависит от Infrastructure/WebAPI.
- При работе с БД прочитай [ADR-001](../docs/adr/backend/001-db.md):
  выбрана PostgreSQL; не считай ORM и миграции уже настроенными.
- При работе с аутентификацией прочитай [ADR-003](../docs/adr/backend/003-auth.md):
  внешний OIDC IdP и локальная проверка JWT по JWKS; собственную выдачу JWT не вводим.
- При работе с SignalR прочитай [ADR-006](../docs/adr/backend/006-realtime-ticket-auth.md):
  в URL передаётся одноразовый ticket, а не JWT. Realtime и worker пока
  описаны в документации, отдельных проектов в solution ещё нет.
- Для тестов следуй [ADR-005](../docs/adr/backend/005-testing.md): NUnit,
  FakeItEasy; интеграционные — WebApplicationFactory и Testcontainers.
  Не добавляй альтернативный раннер или библиотеку моков.

## Запуск и проверка

- Восстановление и сборка: `dotnet restore shubcord.sln`, затем
  `dotnet build shubcord.sln --no-restore`.
- Проверка форматирования: `dotnet format shubcord.sln --verify-no-changes`.
- Запуск API: `dotnet run --project app/app.Host/app.Host.csproj`.
  Health endpoint — `/api/health`, Swagger включён в Development;
  адреса запуска смотри в `app/app.Host/Properties/launchSettings.json`.
- Тестовые проекты: `app.Application.Tests` (unit) и `app.Infrastructure.Tests`
  (интеграционные, Testcontainers Postgres; нужен Docker). Запускай затронутые
  через `dotnet test <путь-к-тестовому.csproj>`.
  Успешный `dotnet test` без найденных тестов не подтверждает проверку поведения.
