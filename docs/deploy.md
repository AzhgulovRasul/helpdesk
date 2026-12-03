# Деплой

```mermaid
flowchart LR
    pages[GitHub Pages] -- Blazor WASM --> browser[Браузер]
    browser -- REST + JWT --> api[ASP.NET Core API<br/>Render, Docker]
    api -- SignalR --> browser
    api -- EF Core --> db[(PostgreSQL)]
    api -. по желанию .-> llm[OpenAI-совместимая LLM]
```

## 1. API и база на Render

[![Deploy to Render](https://render.com/images/deploy-to-render-button.svg)](https://render.com/deploy?repo=https://github.com/AzhgulovRasul/helpdesk)

Кнопка создаёт по [render.yaml](../render.yaml) веб-сервис `helpdesk-api` и базу `helpdesk-db`. Строку подключения и ключ JWT Render подставляет сам. После сборки откройте адрес сервиса и добавьте `/swagger`.

Ограничения бесплатного тарифа:

- сервис засыпает после 15 минут без запросов, пробуждение занимает около минуты;
- бесплатная база PostgreSQL перестаёт работать через 30 дней, ещё через 14 дней Render удаляет её вместе с данными;
- бесплатная база в одном workspace может быть только одна.

Вместо базы Render подойдёт любой PostgreSQL, например Neon: задайте его строку подключения в `ConnectionStrings__Default`. Чтобы поиск по кириллице не зависел от регистра, локаль базы должна быть UTF-8, а не `C`.

## 2. Фронтенд на GitHub Pages

1. Settings → Pages → Source: **GitHub Actions**.
2. Settings → Secrets and variables → Actions → Variables → New repository variable: `API_URL` с адресом сервиса на Render, например `https://helpdesk-api.onrender.com`. Адрес берите из панели Render: к имени может добавиться суффикс.
3. Actions → **Deploy frontend to GitHub Pages** → Run workflow.

Пока переменной `API_URL` нет, этот workflow пропускается. Дальше он запускается на каждый push в `main`.

## 3. Проверить после деплоя

- Вход демо-аккаунтом, поиск `ПРИНТЕР` находит заявку про принтер.
- Лимит входа: после 30 попыток входа за минуту с одного компьютера попробуйте войти с другой сети. Если там тоже ответ 429, сервис видит адрес прокси и лимит общий для всех.

## Переменные окружения API

| Переменная | Значение |
|---|---|
| `ConnectionStrings__Default` | строка `postgres://…` или строка Npgsql |
| `Jwt__Key` | случайная строка от 32 символов |
| `Jwt__Issuer` | `helpdesk` |
| `Cors__Origin` | `https://azhgulovrasul.github.io` |
| `PORT` | `8080`, на нём слушает образ |
| `Llm__BaseUrl`, `Llm__ApiKey`, `Llm__Model` | необязательно, адрес оканчивается на `/v1`; для платной LLM задайте расходный лимит у провайдера |
| `Jwt__LifetimeMinutes`, `Jwt__RefreshDays` | необязательно, по умолчанию 15 и 14 |
| `RateLimit__AuthPerMinute`, `RateLimit__ClassifyPerMinute` | необязательно, по умолчанию 30 и 20 |
| `Seed__Demo` | `false`, чтобы не создавать демо-аккаунты |
