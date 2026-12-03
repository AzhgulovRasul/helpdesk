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

После деплоя приложение открывается по адресу <https://azhgulovrasul.github.io/helpdesk/>. На бесплатном хостинге первый запрос после простоя идёт до минуты.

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

- Без CQRS, MediatR и репозиториев поверх EF Core: для такого объёма хватает сервисов. Правила статусов лежат в модели (`Ticket.ChangeStatus`).
- Параллельное изменение заявки ловится по `xmin` PostgreSQL и отдаёт 409.
- Роль читается из базы на каждом запросе, поэтому смена роли действует сразу.
- Токены лежат в `localStorage`: фронтенд и API на разных доменах, а cookie между ними браузеры блокируют. Внедрённый на страницу скрипт смог бы их прочитать.
- Access-токен живёт 15 минут, refresh-токен 14 дней и действует один раз. Выход отзывает сессию, но выданный access-токен работает до истечения срока.
- Лимиты запросов хранятся в памяти одного экземпляра. За прокси хостинга лимит входа может оказаться общим для всех посетителей. Лимит подсказки категории обходится новыми регистрациями.
- Миграции применяются при старте. Для нескольких экземпляров их стоит вынести в отдельный шаг.
- Демо-пароль публичный, поэтому демо-аккаунты ограничены: их роли не меняются, администраторов они не назначают и email настоящих пользователей не видят. Заявки, имена и отделы видят, так что для настоящих данных задайте `Seed__Demo=false` до первого запуска.
- Дальше: вложения.
