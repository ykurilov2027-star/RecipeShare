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

SQLite використовує рядок підключення `DefaultConnection` із `appsettings.json`.
