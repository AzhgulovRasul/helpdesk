# Helpdesk — система заявок IT-поддержки

[![CI](https://github.com/AzhgulovRasul/helpdesk/actions/workflows/ci.yml/badge.svg)](https://github.com/AzhgulovRasul/helpdesk/actions/workflows/ci.yml)

Сотрудник создаёт заявку, специалист берёт её в работу, администратор видит статистику. ASP.NET Core API, Blazor WebAssembly, PostgreSQL.

![Список заявок у специалиста](docs/tickets.png)

<details>
<summary>Ещё скриншоты</summary>

![Карточка заявки с внутренним комментарием](docs/ticket.png)

![Статистика у администратора](docs/stats.png)

</details>

## Демо

После деплоя приложение открывается по адресу <https://azhgulovrasul.github.io/helpdesk/>, Swagger по адресу сервиса на Render с `/swagger`. API на бесплатном хостинге засыпает: первый запрос после простоя идёт до минуты.

| Роль | Email | Пароль |
|---|---|---|
| Сотрудник | `employee@demo.kz` | `Demo123!` |
| Специалист | `agent@demo.kz` | `Demo123!` |
| Администратор | `admin@demo.kz` | `Demo123!` |

## Возможности

- Заявки с фильтрами, поиском, комментариями (в том числе внутренними) и историей изменений.
- Статусы по правилам: `New → InProgress ⇄ WaitingForUser`, `InProgress → Resolved → Closed`. Вернуть решённую заявку в работу может только её автор.
- Три роли, права проверяет сервер. Вход по JWT с refresh-токенами и ограничением частоты запросов.
- Уведомления в реальном времени через SignalR.
- Подсказка категории и приоритета: LLM, а без неё ключевые слова.
- Статистика и управление ролями для администратора.

## Стек

.NET 10 · ASP.NET Core Web API · SignalR · Entity Framework Core · PostgreSQL · Blazor WebAssembly · MudBlazor · xUnit · Testcontainers · Docker

```mermaid
flowchart LR
    pages[GitHub Pages] -- Blazor WASM --> browser[Браузер]
    browser -- REST + JWT --> api[ASP.NET Core API<br/>Render, Docker]
    api -- SignalR --> browser
    api -- EF Core --> db[(PostgreSQL)]
    api -. по желанию .-> llm[OpenAI-совместимая LLM]
```

## Запуск локально

Нужны Docker и .NET 10 SDK.

```bash
git clone https://github.com/AzhgulovRasul/helpdesk.git
cd helpdesk
docker compose up --build
```

Фронтенд во втором терминале:

```bash
dotnet run --project src/Helpdesk.Web
```

Приложение: <http://localhost:5260>, Swagger: <http://localhost:8080/swagger>.

Тесты (интеграционные сами поднимают PostgreSQL в Docker):

```bash
dotnet test
```

## Деплой

API и база на Render по [render.yaml](render.yaml), фронтенд на GitHub Pages. Шаги и переменные окружения: [docs/deploy.md](docs/deploy.md).

## Решения и ограничения

- Без CQRS, MediatR и репозиториев поверх EF Core: для такого объёма хватает сервисов, правила статусов лежат в модели.
- Параллельное изменение заявки ловится по `xmin` PostgreSQL и отдаёт 409. Миграции применяются при старте: для учебного проекта это нормально.
- Токены лежат в `localStorage`, потому что cookie между доменами фронтенда и API браузеры блокируют. Access-токен живёт 15 минут, refresh-токен одноразовый.
- Демо-пароль публичный: для настоящих данных задайте `Seed__Demo=false` до первого запуска.
- Дальше: вложения. Остальные ограничения: [docs/decisions.md](docs/decisions.md).
