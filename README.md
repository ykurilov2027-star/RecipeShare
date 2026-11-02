# RecipeShare API

Початковий Web API для платформи обміну кулінарними рецептами на ASP.NET Core з SQLite.

## Вимоги

- .NET 10 SDK

## Запуск

```powershell
dotnet restore
dotnet run
```

У середовищі розробки документація Swagger доступна за адресою `/swagger`.
Перевірити стан API можна запитом `GET /api/health`.

## Моделі

- `Category` — категорія рецептів.
- `Recipe` — рецепт із описом, інгредієнтами, інструкціями, часом приготування та категорією.
- `Registration` — реєстрація учасника на рецепт зі статусом `Pending`, `Confirmed` або `Cancelled`.

SQLite використовує рядок підключення `DefaultConnection` із `appsettings.json`.

## API реєстрацій і рецептів

- `GET /api/recipes` — список із параметрами `Page`, `PageSize` (1–100), `Search`, `CategoryId`, `SortBy` (`title`, `categoryName`, `registrationCount`, `cookingTimeInMinutes`) та `Order` (`asc`, `desc`). Відповідь містить `Items` і `TotalCount`.
- `GET /api/recipes/{id}` — деталі рецепта з категорією та реєстраціями.
- `POST /api/recipes` — створити рецепт, передавши назву, опис, інгредієнти, інструкції, час приготування та наявний `CategoryId`.
- `GET /api/recipes/{recipeId}/registrations` — реєстрації рецепта.
- `GET /api/recipes/{recipeId}/registrations/{registrationId}` — одна реєстрація.
- `POST /api/recipes/{recipeId}/registrations` — створити реєстрацію, передавши `AttendeeName` та `AttendeeEmail`.

Некоректні DTO та параметри запиту повертають `400`. Доменні помилки повертаються як RFC Problem Details: `404` для відсутнього ресурсу, `409` для повторної реєстрації тієї самої email-адреси на той самий рецепт, `422` для порушення доменних правил і `500` для неочікуваних помилок. Відповідь містить `traceId`.

Для створення або оновлення схеми локальної SQLite-бази застосуйте міграції:

```powershell
dotnet tool restore
dotnet ef database update
```
