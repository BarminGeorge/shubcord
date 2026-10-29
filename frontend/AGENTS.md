# Frontend

Действует только внутри `frontend/` вместе с корневым `AGENTS.md`.
Приложение и рабочий каталог команд — `frontend/shubcord/`.

## Разработка

- Используй pnpm и существующий `pnpm-lock.yaml`; установка —
  `pnpm install --frozen-lockfile`. Требование к Node задано в `package.json`.
  Не создавай lock-файлы других менеджеров.
- React + TypeScript + Vite SPA; решение — [ADR-002](../docs/adr/frontend/002-frontend-react-vite.md).
  HTML и точка входа находятся в `src/app/`, а не в корне приложения.
- Фичи размещай в `src/modules/` по [его правилам](shubcord/src/modules/README.md),
  общие сущности — в `src/entities/`, переиспользуемый код — в `src/shared/`.
  Зависимости направлены `app → modules → entities → shared`;
  модули независимы, внешний доступ — через публичные `index.ts`.
- Серверные данные веди через TanStack Query, общее клиентское состояние —
  через Zustand, локальное состояние компонента — средствами React.
- Стили и простые переходы пиши на Tailwind; собственный CSS — когда утилит
  недостаточно. Конфигурация ESLint и `.prettierrc` — источник правил
  форматирования, именования файлов и порядка импортов.
- Сохраняй соглашения компонентов: функциональные компоненты, именованные
  функции через `function`, имена из нескольких слов (`UiButton`), props через
  `interface`, явные возвращаемые типы. Для простых async-операций допустимы
  `.then()`/`.catch()`, для последовательных — `async`/`await`.
- Для auth и realtime используй [ADR-003](../docs/adr/backend/003-auth.md)
  и [ADR-006](../docs/adr/backend/006-realtime-ticket-auth.md): PKCE,
  перед подключением к хабу — новый одноразовый ticket. Клиент SignalR
  описан в архитектуре, но пока не установлен.

## Запуск и проверка

- Dev server: `pnpm dev` (порт 8080); production preview: `pnpm preview` после сборки.
- Проверки кода: `pnpm lint` и `pnpm build` (включает `tsc -b`).
- Тесты: `pnpm exec vitest run`; отдельный файл —
  `pnpm exec vitest run src/<путь>.test.tsx`. `pnpm test` запускает watch-режим.
  Конфигурация использует jsdom и `src/**/*.{test,spec}.{ts,tsx}`;
  тестовых файлов пока нет. Не скрывай их отсутствие через `--passWithNoTests`.
- Для проверки форматирования конкретных файлов используй
  `pnpm exec prettier --check <пути>`; `pnpm format` перезаписывает весь проект.
